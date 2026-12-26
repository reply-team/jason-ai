// The audience family over People Data Labs' API (https://docs.peopledatalabs.com/docs/reference-person-search-api). A search
// is a few POST /v5/person/search requests; it ends inside the call and answers `finished`, so nothing is left to read or stop.
//
// Every record an answer carries costs one credit, so the records bought, and not the people kept, are what `count` bounds.
// Each request after the first leaves out the people already bought and the companies already full, which a `scroll_token`
// cannot do: it goes with the exact query that made it. An answer that is lost may have been charged, People Data Labs keeps no
// list of searches to look in, and the same request would be charged again: so no request is ever made a second time.
import { get, post, raise } from "./modules/http.js";

const BASE = "https://api.peopledatalabs.com/v5";
const VENDOR = "People Data Labs";
const SEARCH = "/person/search";

// https://docs.peopledatalabs.com/docs/errors
const STATUSES = { 400: "rejected", 401: "key_refused", 402: "no_credits", 429: "rate_limited" };

// What is asked about each person: nothing Jason has no use for. A phone number is asked for only where the search says so.
const FIELDS = ["id", "first_name", "last_name", "job_title", "job_title_levels", "job_company_id", "job_company_name",
  "job_company_website", "job_company_size", "job_company_industry", "location_name", "linkedin_url", "work_email"];
const PHONES = ["mobile_phone", "phone_numbers"];

// The filters whose values People Data Labs lists, by its own names for them.
const TYPEAHEADS = { job_titles: "title", company_domains: "website", industries: "industry", places: "all_location" };

// The most records one request returns, and the fewest worth one of the ten requests a minute.
const PAGE = 100;
const SMALL_PAGE = 10;

const CALL_MS = 20000;

// The runtime refuses a result above 1 MiB. Nothing more is bought once the people without their records pass the first
// bound, so nobody paid for is dropped, and the records are left out from the last person back until the second holds.
const PEOPLE_BYTES = 700000;
const RESULT_BYTES = 950000;
const RAW = 16384;

export function invoke(operation, input, context) {
  switch (operation) {
    case "audience.search":
      return search(input, context);
    case "audience.availability":
      return availability();
    case "audience.filter_values":
      return filterValues(input.args);
    case "audience.preview":
      throw host.fail({ class: "permanent", code: "capability_not_offered", message: "People Data Labs has no free count (audience.preview): it says how many people match only beside people it charges for, so nothing was asked. A search buys at most its count, one credit a person" });
    case "audience.search_cancel":
      if (context.attempt_number > 1) {
        return { result: { items: [{ status: "already_ended", ended_as: null }] } };
      }
      throw noSearch();
    case "audience.search_status":
      throw noSearch();
    default:
      throw host.fail({ class: "validation", code: "unknown_operation", message: "the People Data Labs plugin performs the audience operations alone" });
  }
}

function noSearch() {
  return host.fail({ class: "permanent", code: "search_not_found", message: "a People Data Labs search ends inside its own call, so there is none to read or stop" });
}

function search(input, context) {
  const args = input.args;
  const definition = input.definition;
  if (typeof context.unsettled_since === "string") {
    raise(VENDOR, "before repeating", { trouble: "lost", id: null, status: 0 },
      "an earlier attempt may have bought people, and a repeat would be charged again, so nothing was searched. See the usage on your People Data Labs dashboard, then make a new search");
  }

  const pdl = provider();
  const wants = {
    perCompany: Number.isInteger(args.people_per_company) ? args.people_per_company : 1,
    withoutEmail: args.include_without_email === true,
    phones: args.find_phones === true,
  };
  const fields = FIELDS.concat(wants.phones ? PHONES : []).join(",");
  const page = Math.min(PAGE, Math.max(SMALL_PAGE, Math.ceil(args.count / 4)));
  const companies = definition.company_domains ? distinct(definition.company_domains) : [null];

  const people = [];
  const seen = {};
  const atCompany = {};
  let bought = 0;
  let bytes = 0;
  let stopped = false;
  for (let at = 0; at < companies.length && !stopped; at++) {
    let here = 0;
    while (!stopped) {
      const room = companies[at] === null ? page : Math.min(PAGE, wants.perCompany - here);
      let size = Math.min(room, args.count - bought);
      if (size < 1 || bytes >= PEOPLE_BYTES) {
        break;
      }
      if (bought === 0 && !wants.withoutEmail) {
        // One person first: a plan that withholds addresses is found out for one credit, and not for a page of them.
        size = 1;
      }
      if (Date.parse(context.deadline) - Date.now() < CALL_MS + 5000) {
        if (bought === 0) {
          raise(VENDOR, "searching", { trouble: "unavailable", id: null, status: 0 }, "the time for one search ran out");
        }
        host.log("warn", "the time for one search ran out, so it ends with the people already bought", { bought });
        stopped = true;
        break;
      }

      const query = queryOf(definition, companies[at], wants, seen, atCompany);
      const answer = ask(pdl, { query, size, data_include: fields, titlecase: true });
      if (answer.trouble !== undefined) {
        const trouble = answer.trouble === "too_large" ? "lost" : answer.trouble;
        if (bought === 0) {
          raise(VENDOR, "searching", { trouble, id: answer.id, status: answer.status },
            trouble === "lost" ? "up to " + size + " credits may have been spent, and nothing is asked again" : undefined);
        }
        // The people so far are paid for and are kept; whatever went wrong, this request is not made again.
        host.log("warn", "a request failed, so the search ends with the people already bought",
          { trouble, status: answer.status, bought, may_be_charged_too: trouble === "lost" ? size : 0 });
        stopped = true;
        break;
      }

      let fresh = 0;
      for (const record of answer.people) {
        bought++;
        if (record === null || typeof record !== "object" || typeof record.id !== "string" || seen[record.id] !== undefined) {
          continue;
        }
        fresh++;
        here++;
        const company = text(record.job_company_id, 256) || text(record.job_company_name, 256);
        seen[record.id] = company;
        if (record.work_email === true && !wants.withoutEmail) {
          throw host.fail({ class: "permanent", code: "feature_unavailable", message: "this People Data Labs plan says that a person has an email address and does not give it, as the free plan does, so the search stopped after " + bought + " credit(s) with nobody taken. A Pro plan gives addresses; a search with include_without_email takes people without one" });
        }

        const person = personOf(record, wants.phones);
        if ((company !== null && atCompany[company] >= wants.perCompany)
          || (!wants.withoutEmail && !person.channels.some((channel) => channel.channel === "email"))) {
          continue;
        }
        if (company !== null) {
          atCompany[company] = (atCompany[company] || 0) + 1;
        }
        people.push(person);
        bytes += weigh(person) - weigh(person.raw);
      }
      if (answer.people.length > 0 && fresh === 0) {
        host.log("warn", "People Data Labs gave only people it was asked to leave out, so the search ends", { bought });
        stopped = true;
      }
      if (answer.people.length < size) {
        break;
      }
    }
  }

  host.log("info", "searched People Data Labs", { bought, people: people.length });
  return { result: { items: [{ status: "finished", reference: null, found: people.length, people: fitted(people) }] } };
}

// The definition as an Elasticsearch query of the types the reference accepts. Every value is a member of the JSON body, so
// none can be read as part of the query.
function queryOf(definition, domain, wants, seen, atCompany) {
  const must = [];
  const mustNot = [];
  const anyOf = (field, values) => must.push({ terms: { [field]: values } });
  const either = (choices) => must.push({ bool: { should: choices, minimum_should_match: 1 } });
  if (definition.job_titles) {
    either(distinct(definition.job_titles).map((title) => ({ match_phrase: { "job_title.text": title } })));
  }
  if (definition.seniorities) {
    anyOf("job_title_levels", definition.seniorities);
  }
  if (domain !== null) {
    must.push({ term: { job_company_website: domain } });
  }
  if (definition.industries) {
    anyOf("job_company_industry", distinct(definition.industries));
  }
  if (definition.company_sizes) {
    anyOf("job_company_size", definition.company_sizes);
  }
  if (definition.places) {
    const places = distinct(definition.places);
    either(["location_country", "location_region", "location_name"].map((field) => ({ terms: { [field]: places } })));
  }
  if (!wants.withoutEmail) {
    must.push({ exists: { field: "work_email" } });
  }

  // A search takes a thousand people at most, and a list in a query a thousand values.
  const full = Object.keys(atCompany).filter((company) => atCompany[company] >= wants.perCompany);
  if (full.length > 0) {
    mustNot.push({ terms: { job_company_id: full } });
  }
  const ids = Object.keys(seen);
  if (ids.length > 0) {
    mustNot.push({ terms: { id: ids } });
  }
  return { bool: mustNot.length > 0 ? { must, must_not: mustNot } : { must } };
}

// One search request: `{ people }`, or the trouble. Nobody left is a 404 of People Data Labs' own, and is free.
function ask(pdl, body) {
  const answer = post(pdl, SEARCH, body);
  if (answer.status === 404 && answer.id === "not_found") {
    return { people: [], headers: answer.headers, status: 404 };
  }
  if (answer.trouble === undefined) {
    return Array.isArray(answer.json.data)
      ? { people: answer.json.data, headers: answer.headers, status: answer.status }
      : { trouble: "lost", id: null, headers: answer.headers, status: answer.status };
  }
  return answer;
}

// The credits left are a header of a search's answer. A search nobody can match is answered with nobody, which is free.
function availability() {
  const answer = ask(provider(), { query: { bool: { must_not: [{ match_all: {} }] } }, size: 1, data_include: "id" });
  if (answer.trouble !== undefined && answer.trouble !== "no_credits") {
    raise(VENDOR, "reading the credits", Object.assign({}, answer, { trouble: answer.trouble === "rejected" ? "refused" : answer.trouble }));
  }
  const said = answer.headers["x-totallimit-remaining"];
  const left = typeof said === "string" && /^\d{1,15}$/.test(said.trim()) ? Number(said) : null;
  const available = answer.trouble === undefined && left !== 0;
  return {
    result: {
      available,
      reason: available ? null : "no_credits",
      detail: null,
      credits: { balance: left, price_per_person: 1, currency: "credits" },
      headroom: null,
      vendor: { status: null },
    },
  };
}

function filterValues(args) {
  if (!Object.prototype.hasOwnProperty.call(TYPEAHEADS, args.filter)) {
    throw host.fail({ class: "validation", code: "filter_unknown", message: "People Data Labs lists values for " + Object.keys(TYPEAHEADS).join(", ") + "; the definition's schema names every value of the other filters" });
  }
  const answer = get(provider(), "/autocomplete", { field: TYPEAHEADS[args.filter], text: args.query, size: args.limit });
  if (answer.status === 404 && answer.id === "not_found") {
    return { result: { values: [] } };
  }
  if (answer.trouble !== undefined || !Array.isArray(answer.json.data)) {
    raise(VENDOR, "listing a filter's values", answer.trouble === undefined ? { trouble: "lost", id: null, status: answer.status }
      : Object.assign({}, answer, { trouble: answer.trouble === "rejected" ? "refused" : answer.trouble }));
  }
  const names = answer.json.data.map((entry) => (entry ? entry.name : null))
    .filter((name) => typeof name === "string" && name.trim().length > 0 && name.length <= 200)
    // A company's website may be a path under somebody else's domain, which the definition does not take.
    .filter((name) => args.filter !== "company_domains" || /^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$/.test(name));
  return { result: { values: distinct(names).slice(0, args.limit) } };
}

function provider() {
  const configured = host.config("api_key");
  const key = typeof configured === "string" && configured.length > 0 ? configured : host.env("PDL_API_KEY");
  if (typeof key !== "string" || key.length === 0) {
    throw host.fail({ class: "permanent", code: "unauthorized", message: "neither the key api_key under Plugins:Config:people-data-labs nor PDL_API_KEY names an API key" });
  }
  return { base: BASE, headers: { "X-Api-Key": key }, timeout_ms: CALL_MS, troubleOf: (status) => STATUSES[status] || null };
}

// One person. A plan without contact data answers true or false where an address or a number would stand, so only text is one.
function personOf(record, phones) {
  const channels = [];
  const email = text(record.work_email, 320);
  if (email !== null && email.indexOf("@") > 0) {
    channels.push({ channel: "email", value: email.toLowerCase() });
  }
  const numbers = Array.isArray(record.phone_numbers) ? record.phone_numbers : [];
  const phone = phones ? text(record.mobile_phone, 500) || text(numbers[0], 500) : null;
  if (phone !== null) {
    channels.push({ channel: "phone", value: phone });
  }
  const linkedin = text(record.linkedin_url, 400);
  if (linkedin !== null) {
    // Kept with no scheme: linkedin.com/in/name.
    channels.push({ channel: "linkedin", value: /^https?:\/\//i.test(linkedin) ? linkedin : "https://www." + linkedin.replace(/^www\./i, "") });
  }

  const raw = JSON.stringify(record);
  const domain = text(record.job_company_website, 253);
  return {
    external_id: record.id.slice(0, 256),
    first_name: text(record.first_name, 200),
    last_name: text(record.last_name, 200),
    title: text(record.job_title, 200),
    company: {
      name: text(record.job_company_name, 200),
      domain: domain === null ? null : domain.toLowerCase(),
      size: text(record.job_company_size, 64),
      industry: text(record.job_company_industry, 200),
    },
    location: text(record.location_name, 500),
    channels,
    raw: raw.length <= RAW ? raw : null,
  };
}

// The people with as many of the records as the result has room for.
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

// The values as People Data Labs keeps them, in lower case, none twice.
function distinct(values) {
  const lowered = values.map((value) => value.trim().toLowerCase());
  return lowered.filter((value, at) => lowered.indexOf(value) === at);
}

function text(value, max) {
  return typeof value === "string" && value.trim().length > 0 ? Array.from(value).slice(0, max).join("") : null;
}
