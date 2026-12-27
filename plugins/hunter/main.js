// The audience family over Hunter's API (https://hunter.io/api-documentation/v2): the people Hunter knows at a list of company
// domains. A search is one GET /v2/domain-search a domain, in the definition's order, until the count is reached; it ends
// inside the call and answers `finished`, so nothing is left to read or to stop. A preview is the free GET /v2/email-count.
//
// What a lost answer costs: Hunter keeps no list of searches to look in, and charges nothing for "a repeat of the same search
// in the same billing period". So the repeat of an attempt that may have searched makes the same requests again, which finds the
// same people for no credit, once GET /v2/account shows that the billing period cannot have renewed since; where it may have,
// nothing is asked again, since the repeat could be charged. Once a company was charged for, the search never fails: whatever
// goes wrong next, it ends with the people it has.
import { get, raise } from "./modules/http.js";

const BASE = "https://api.hunter.io/v2";
const VENDOR = "Hunter";

// Hunter's statuses, by its reference: 403 is its rate limit and 429 its usage limit, the other way round from most. A 429
// without Hunter's own error in it is not its word on the credits, so `provider` reads it as a rate limit.
const STATUSES = { 400: "rejected", 401: "key_refused", 403: "rate_limited", 422: "rejected", 429: "no_credits" };

// The most addresses one request returns, and the most a free plan is given of one domain.
const PAGE = 100;
const FREE_PAGE = 10;

const CALL_MS = 15000;
const HOUR_MS = 60 * 60 * 1000;
const DAY_MS = 24 * HOUR_MS;

// The runtime refuses a result above 1 MiB. No other domain is asked once the people without their records pass the first
// bound, so nobody paid for is dropped, and the records are left out from the last person back until the second holds.
const PEOPLE_BYTES = 700000;
const RESULT_BYTES = 950000;
const RAW = 16384;

// The one key of Hunter's department counts that is not the filter's own word.
const COUNTED_AS = { finance: "finance & accounting" };

export function invoke(operation, input, context) {
  switch (operation) {
    case "audience.preview":
      return preview(input);
    case "audience.search":
      return search(input, context);
    case "audience.availability":
      return availability();
    case "audience.filter_values":
      // Hunter's API lists no values for its filters; the definition's schema names every value the closed ones take.
      throw host.fail({ class: "permanent", code: "capability_not_offered", message: "Hunter's API offers no values for its filters (audience.filter_values); the definition's schema lists them" });
    case "audience.search_cancel":
      if (context.attempt_number > 1) {
        return { result: { items: [{ status: "already_ended", ended_as: null }] } };
      }
      throw noSearch();
    case "audience.search_status":
      throw noSearch();
    default:
      throw host.fail({ class: "validation", code: "unknown_operation", message: "the Hunter plugin performs the audience operations alone" });
  }
}

function noSearch() {
  return host.fail({ class: "permanent", code: "search_not_found", message: "a Hunter search ends inside its own call, so Hunter holds none to read or stop" });
}

function search(input, context) {
  const hunter = provider();
  const args = input.args;
  const filters = filtersOf(input.definition);
  const perCompany = Number.isInteger(args.people_per_company) ? args.people_per_company : 1;
  if (typeof context.unsettled_since === "string") {
    holdRepeat(hunter, Date.parse(context.unsettled_since));
  }

  const people = [];
  const seen = {};
  let largest = PAGE;
  let bytes = 0;
  let credits = 0;
  let charged = false;
  const domains = domainsOf(input.definition);
  for (let at = 0; at < domains.length && people.length < args.count && bytes < PEOPLE_BYTES; at++) {
    if (Date.parse(context.deadline) - Date.now() < CALL_MS + 5000) {
      if (!charged) {
        raise(VENDOR, "searching", { trouble: "unavailable", id: null, status: 0 }, "the time for one search ran out");
      }
      host.log("warn", "the time for one search ran out, so it ends with the people already paid for", { searched: at, companies: domains.length });
      break;
    }

    const ask = () => get(hunter, "/domain-search", Object.assign(
      { domain: domains[at], type: "personal", limit: Math.min(perCompany, args.count - people.length, largest), offset: 0 }, filters));
    let answer = ask();
    if (answer.id === "pagination_error" && largest === PAGE) {
      // A free plan is given ten addresses of a domain and refuses to be asked for more.
      largest = FREE_PAGE;
      host.log("info", "the Hunter plan gives ten people of one company at most", {});
      answer = ask();
    }

    const data = answer.trouble === undefined ? answer.json.data : null;
    const emails = data && Array.isArray(data.emails) ? data.emails : null;
    if (emails === null) {
      const trouble = answer.trouble === undefined || answer.trouble === "too_large" ? "lost" : answer.trouble;
      if (!charged) {
        raise(VENDOR, "searching", { trouble, id: answer.id, status: answer.status });
      }
      if (trouble === "rejected") {
        host.log("warn", "Hunter refused one company, which was passed over", { company: at + 1 });
        continue;
      }
      host.log("warn", "a request failed, so the search ends with the people already paid for", { trouble, status: answer.status, searched: at, companies: domains.length });
      break;
    }

    charged = charged || emails.length > 0;
    credits += Number(answer.headers["x-credits-used"]) || 0;
    for (const email of emails) {
      const person = personOf(email, data, domains[at]);
      if (person !== null && seen[person.external_id] !== true && people.length < args.count) {
        seen[person.external_id] = true;
        people.push(person);
        bytes += weigh(person) - weigh(person.raw);
      }
    }
  }

  host.log("info", "searched Hunter", { people: people.length, credits_used: credits });
  return { result: { items: [{ status: "finished", reference: null, found: people.length, people: fitted(people) }] } };
}

// Lets the repeat of an attempt that may have searched go on only where it costs nothing. `reset_date` is the day the billing
// period ends; periods renew on that day of a month, whichever month, and a day is a different moment in every time zone.
function holdRepeat(hunter, since) {
  const account = accountOf(hunter);
  const day = /^\d{4}-\d{2}-(\d{2})/.exec(String(account.reset_date));
  let renewed = day === null || !Number.isFinite(since) || Date.now() - since > 27 * DAY_MS;
  const last = Date.now() + 14 * HOUR_MS;
  for (let at = Math.ceil((since - 36 * HOUR_MS) / DAY_MS) * DAY_MS; !renewed && at <= last; at += DAY_MS) {
    const date = new Date(at);
    const monthEnds = new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth() + 1, 0)).getUTCDate();
    renewed = date.getUTCDate() === Math.min(Number(day[1]), monthEnds);
  }

  if (renewed) {
    raise(VENDOR, "before repeating", { trouble: "lost", id: null, status: 200 },
      "an earlier attempt may have searched, and the billing period may have renewed since, so a repeat could be charged again; nothing was searched. See the usage on your Hunter dashboard, then make a new search");
  }
}

function preview(input) {
  const hunter = provider();
  const definition = input.definition;
  const counted = countedBy(definition);
  if (counted === null) {
    return { result: { count: null, companies: null, sample: [] } };
  }

  const perCompany = Number.isInteger(input.args.people_per_company) ? input.args.people_per_company : 1;
  let count = 0;
  let companies = 0;
  for (const domain of domainsOf(definition)) {
    const answer = get(hunter, "/email-count", { domain, type: "personal" });
    const held = answer.trouble === undefined ? counted(answer.json.data) : null;
    if (held === null) {
      raise(VENDOR, "counting", answer.trouble === undefined ? { trouble: "lost", id: null, status: answer.status } : answer);
    }
    count += Math.min(held, perCompany);
    companies += held > 0 ? 1 : 0;
  }
  return { result: { count, companies, sample: [] } };
}

// How the free count answers this definition: whole, by department or by seniority, the breakdowns Hunter gives. It has none
// of two filters together, or of the others, so those have no estimate: null.
function countedBy(definition) {
  const used = Object.keys(definition).filter((key) => key !== "domains");
  if (used.length === 0) {
    return (data) => (data && whole(data.personal_emails) ? data.personal_emails : null);
  }
  const by = used[0];
  if (used.length > 1 || (by !== "department" && by !== "seniority")) {
    return null;
  }
  return (data) => {
    const counts = data && data[by];
    if (!counts || typeof counts !== "object") {
      return null;
    }
    return definition[by].reduce((sum, value) => {
      const held = counts[by === "department" && COUNTED_AS[value] ? COUNTED_AS[value] : value];
      return sum + (whole(held) ? held : 0);
    }, 0);
  };
}

// A search of any size takes one credit at least, so an account with less than one cannot search.
function availability() {
  const requests = accountOf(provider()).requests;
  const pool = requests && requests.credits ? requests.credits : null;
  const left = pool !== null ? pool.remaining : requests && requests.searches ? requests.searches.remaining : null;
  if (typeof left !== "number" || !(left >= 0)) {
    raise(VENDOR, "reading the account", { trouble: "lost", id: null, status: 200 });
  }
  const available = left >= 1;
  return {
    result: {
      available,
      reason: available ? null : "no_credits",
      detail: null,
      // No price of one person: Hunter charges by the ten returned of each company, or by the one under some filters.
      credits: { balance: left, price_per_person: null, currency: pool !== null ? "credits" : "searches" },
      headroom: null,
      vendor: { status: null },
    },
  };
}

function accountOf(hunter) {
  const answer = get(hunter, "/account", {});
  const data = answer.trouble === undefined ? answer.json.data : null;
  if (!data || typeof data !== "object") {
    const trouble = answer.trouble === undefined || answer.trouble === "too_large" ? "lost" : answer.trouble === "rejected" ? "refused" : answer.trouble;
    raise(VENDOR, "reading the account", { trouble, id: answer.id, status: answer.status });
  }
  return data;
}

function provider() {
  const configured = host.config("api_key");
  const key = typeof configured === "string" && configured.length > 0 ? configured : host.env("HUNTER_API_KEY");
  if (typeof key !== "string" || key.length === 0) {
    throw host.fail({ class: "permanent", code: "unauthorized", message: "neither the key api_key under Plugins:Config:hunter nor HUNTER_API_KEY names an API key" });
  }
  return { base: BASE, headers: { "X-API-KEY": key }, timeout_ms: CALL_MS, troubleOf: (status, id) => (status === 429 && id === null ? "rate_limited" : STATUSES[status] || null) };
}

function domainsOf(definition) {
  const domains = definition.domains.map((domain) => domain.toLowerCase());
  return domains.filter((domain, at) => domains.indexOf(domain) === at);
}

function filtersOf(definition) {
  const filters = {};
  for (const name of ["department", "seniority", "job_titles", "verification_status"]) {
    if (Array.isArray(definition[name])) {
      filters[name] = definition[name].join(",");
    }
  }
  if (definition.decision_maker === true) {
    filters.decision_maker = "true";
  }
  return filters;
}

// One person, from Hunter's record of their address. Hunter gives a person no identifier, and an identifier is written to the
// journal, where no address belongs: so it is a digest of the address, the same every time the person is found.
function personOf(email, data, domain) {
  if (!email || typeof email.value !== "string" || email.value.indexOf("@") < 1 || email.value.length > 320) {
    return null;
  }

  const channels = [{ channel: "email", value: email.value }];
  if (text(email.phone_number, 500) !== null) {
    channels.push({ channel: "phone", value: text(email.phone_number, 500) });
  }
  if (text(email.linkedin, 400) !== null) {
    // Hunter's reference shows no example of a filled one: a link is kept, and a bare name made the link it stands for.
    const linkedin = text(email.linkedin, 400);
    channels.push({ channel: "linkedin", value: linkedin.indexOf("/") >= 0 ? linkedin : "https://www.linkedin.com/in/" + linkedin });
  }

  const record = {};
  for (const name of Object.keys(email)) {
    if (name !== "sources") {
      record[name] = email[name];
    }
  }
  const raw = JSON.stringify(record);
  return {
    external_id: "email-" + digest(email.value.toLowerCase(), 1) + digest(email.value.toLowerCase(), 2),
    first_name: text(email.first_name, 200),
    last_name: text(email.last_name, 200),
    title: text(email.position, 200),
    company: { name: text(data.organization, 200), domain: text(data.domain, 253) || domain, size: null, industry: null },
    location: null,
    channels,
    raw: raw.length <= RAW ? raw : null,
  };
}

// The people with as many of Hunter's records as the result has room for.
function fitted(people) {
  let bytes = people.reduce((sum, person) => sum + weigh(person) + 1, 1000);
  for (let at = people.length - 1; at >= 0 && bytes > RESULT_BYTES; at--) {
    bytes -= weigh(people[at].raw);
    people[at].raw = null;
  }
  return people;
}

// A value's size as the runtime counts a result: six bytes for each character its encoder escapes, one for any other.
function weigh(value) {
  const json = JSON.stringify(value);
  return json.length + 5 * json.replace(/[ !#$%()*,\-.\/0-9:;=?@A-Z\[\\\]^_a-z{|}~]/g, "").length;
}

// Fourteen hexadecimal digits of a string (the public-domain cyrb53 mix); two seeds make a clash between two people as good as
// impossible.
function digest(value, seed) {
  let h1 = 0xdeadbeef ^ seed;
  let h2 = 0x41c6ce57 ^ seed;
  for (let at = 0; at < value.length; at++) {
    const unit = value.charCodeAt(at);
    h1 = Math.imul(h1 ^ unit, 2654435761);
    h2 = Math.imul(h2 ^ unit, 1597334677);
  }
  h1 = Math.imul(h1 ^ (h1 >>> 16), 2246822507) ^ Math.imul(h2 ^ (h2 >>> 13), 3266489909);
  h2 = Math.imul(h2 ^ (h2 >>> 16), 2246822507) ^ Math.imul(h1 ^ (h1 >>> 13), 3266489909);
  return (4294967296 * (2097151 & h2) + (h1 >>> 0)).toString(16).padStart(14, "0");
}

function text(value, max) {
  return typeof value === "string" && value.trim().length > 0 ? Array.from(value).slice(0, max).join("") : null;
}

function whole(value) {
  return Number.isSafeInteger(value) && value >= 0;
}
