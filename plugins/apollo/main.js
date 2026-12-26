// The audience family over Apollo's API (https://docs.apollo.io/reference/people-api-search). A search is two steps: the
// people search, which is free and names people without a way to reach them, and the bulk enrichment, which gives the address
// and costs a credit a person. It ends inside the call and answers `finished`, so nothing is left to read or stop.
//
// Whatever can be decided from the free answer is decided there, so credits go only on people the audience has room for, and
// nobody is revealed twice in one search. An enrichment whose answer is lost may have been charged, and Apollo keeps no list
// of searches to look in: so none is ever made a second time, by this attempt or by its repeat.
import { post, raise, urlOf } from "./modules/http.js";

const BASE = "https://api.apollo.io/api/v1";
const VENDOR = "Apollo";
const SEARCH = "/mixed_people/api_search";
const REVEAL = "/people/bulk_match";
const CREDITS = "/usage_stats/credit_usage_stats";

// https://docs.apollo.io/reference/status-codes
const STATUSES = { 400: "rejected", 401: "key_refused", 403: "not_permitted", 422: "rejected", 429: "rate_limited" };

// The headcount bands as Apollo's `lower,upper`, which has no open end.
const SIZES = {
  "1-10": "1,10", "11-50": "11,50", "51-200": "51,200", "201-500": "201,500", "501-1000": "501,1000",
  "1001-5000": "1001,5000", "5001-10000": "5001,10000", "10001+": "10001,10000000",
};

// The most people one page names, and the most one enrichment takes.
const PAGE = 100;
const BATCH = 10;

// An invocation makes 64 requests at most. The pages have a bound of their own, since a page may hold nobody there is room for.
const MAX_CALLS = 60;
const MAX_PAGES = 20;
const MAX_URL = 4096;
const CALL_MS = 20000;

// The runtime refuses a result above 1 MiB. Nobody more is paid for once the people without their records pass the first bound,
// so nobody paid for is dropped, and no more records are kept once those kept pass the second.
const PEOPLE_BYTES = 600000;
const RECORDS_BYTES = 300000;
const RAW = 16384;

export function invoke(operation, input, context) {
  switch (operation) {
    case "audience.preview":
      return preview(input);
    case "audience.search":
      return search(input, context);
    case "audience.availability":
      return availability();
    case "audience.search_cancel":
      if (context.attempt_number > 1) {
        return { result: { items: [{ status: "already_ended", ended_as: null }] } };
      }
      throw noSearch();
    case "audience.search_status":
      throw noSearch();
    default:
      throw host.fail({ class: "validation", code: "unknown_operation", message: "the Apollo plugin performs the audience operations alone" });
  }
}

function noSearch() {
  return host.fail({ class: "permanent", code: "search_not_found", message: "an Apollo search ends inside its own call, so there is none to read or stop" });
}

function search(input, context) {
  const args = input.args;
  if (args.find_phones === true) {
    throw host.fail({ class: "permanent", code: "capability_not_offered", message: "Apollo gives a phone number later and not in its answer, so this plugin takes none; nothing was searched. Search again without find_phones" });
  }
  if (typeof context.unsettled_since === "string") {
    raise(VENDOR, "before repeating", { trouble: "lost", id: null, status: 0 },
      "an earlier attempt may have spent credits, and a repeat could spend them again, so nothing was searched. See the credit usage in Apollo's settings, then make a new search");
  }

  const apollo = provider();
  const perCompany = Number.isInteger(args.people_per_company) ? args.people_per_company : 1;
  const withoutEmail = args.include_without_email === true;
  const filters = filtersOf(input.definition, !withoutEmail);
  const inTime = () => Date.parse(context.deadline) - Date.now() >= CALL_MS + 5000;
  const late = { trouble: "unavailable", id: null, status: 0 };

  const people = [];
  const named = {};
  const landed = {};
  const chosenAt = Object.create(null);
  const landedAt = Object.create(null);
  let queue = [];
  let page = 0;
  let more = true;
  let calls = 0;
  let bought = 0;
  let credits = 0;
  let addresses = 0;
  let peopleBytes = 0;
  let recordsBytes = 0;
  let stopped = null;
  while (bought < args.count && peopleBytes < PEOPLE_BYTES) {
    // The free half: the next people there is room for.
    const batch = [];
    while (batch.length < Math.min(BATCH, args.count - bought)) {
      if (queue.length === 0) {
        if (!more || page >= MAX_PAGES || calls >= MAX_CALLS - 1) {
          break;
        }
        const answer = inTime() ? pageOf(apollo, filters, ++page, PAGE) : late;
        calls++;
        if (answer.trouble !== undefined) {
          stopped = answer;
          more = false;
          break;
        }
        queue = answer.people;
        more = queue.length === PAGE;
        continue;
      }

      const found = queue.shift();
      const id = found ? text(found.id, 256) : null;
      if (id === null || named[id] === true || (!withoutEmail && found.has_email !== true)) {
        continue;
      }
      named[id] = true;
      const company = found.organization ? key(found.organization.name) : null;
      if (company !== null) {
        if (chosenAt[company] >= perCompany) {
          continue;
        }
        chosenAt[company] = (chosenAt[company] || 0) + 1;
      }
      batch.push({ id });
    }
    if (batch.length === 0) {
      break;
    }
    if (calls >= MAX_CALLS) {
      host.log("warn", "the requests one search may make are used up, so it ends with the people already paid for", { bought });
      break;
    }
    if (!inTime()) {
      stopped = late;
      break;
    }

    // The half that costs.
    const answer = post(apollo, REVEAL, [], { details: batch });
    calls++;
    const matches = answer.trouble === undefined ? answer.json.matches : null;
    if (!Array.isArray(matches)) {
      stopped = refusalOf(apollo, answer);
      if (stopped.trouble === "lost") {
        host.log("warn", "the answer to an enrichment was lost, and it may have been charged", { may_be_charged: batch.length });
      }
      if (bought === 0) {
        raise(VENDOR, "getting addresses", stopped,
          stopped.trouble === "lost" ? "up to " + batch.length + " credits may have been spent, and nothing is asked again" : HELP[stopped.trouble]);
      }
      break;
    }

    credits += Number(answer.json.credits_consumed) || 0;
    for (const record of matches) {
      // Somebody Apollo cannot match is null, and free.
      if (record === null || typeof record !== "object") {
        continue;
      }
      bought++;
      const person = personOf(record);
      if (person === null || landed[person.external_id] === true) {
        continue;
      }
      const reachable = person.channels.some((channel) => channel.channel === "email");
      addresses += reachable ? 1 : 0;
      // The enrichment tells companies apart by identifier, where the search gave a name alone.
      const company = text(record.organization_id, 256) || key(person.company.name);
      if ((!reachable && !withoutEmail) || (company !== null && landedAt[company] >= perCompany)) {
        continue;
      }
      landed[person.external_id] = true;
      if (company !== null) {
        landedAt[company] = (landedAt[company] || 0) + 1;
      }
      peopleBytes += weigh(person);
      if (recordsBytes < RECORDS_BYTES) {
        person.raw = rawOf(record);
        recordsBytes += weigh(person.raw);
      }
      people.push(person);
    }
    if (!withoutEmail && addresses === 0 && bought >= BATCH) {
      break;
    }
  }

  if (!withoutEmail && bought > 0 && addresses === 0) {
    throw host.fail({ class: "permanent", code: "feature_unavailable", message: "Apollo said that " + bought + " people have a verified email address and gave none of them, so the search stopped with nobody taken and " + credits + " credit(s) spent. See the plan and the credits left in Apollo's settings" });
  }
  if (stopped !== null) {
    if (bought === 0) {
      raise(VENDOR, "searching", unspent(stopped), stopped === late ? "the time for one search ran out" : HELP[stopped.trouble]);
    }
    host.log("warn", "the search was cut short, and ends with the people already paid for", { trouble: stopped.trouble, status: stopped.status, bought });
  }
  host.log("info", "searched Apollo", { bought, credits, people: people.length });
  return { result: { items: [{ status: "finished", reference: null, found: people.length, people }] } };
}

// What to do about a refusal, where Apollo's own code beside it does not say.
const HELP = {
  not_permitted: "the key needs the three endpoints the plugin's README names, and the plan has to include the API",
};

// The people search changes nothing and costs nothing, so one that failed before anything was spent is simply made again.
function unspent(answer) {
  const trouble = { lost: "unavailable", too_large: "refused" }[answer.trouble] || answer.trouble;
  return Object.assign({}, answer, { trouble });
}

// Why an enrichment gave no people. An answer that may follow a charge is lost, whatever its status. Apollo names no error
// for spent credits, so a refusal it does not explain is read beside the credits left, which is free.
function refusalOf(apollo, answer) {
  if (answer.trouble === "rejected" || answer.trouble === "refused") {
    return Object.assign({}, answer, { trouble: creditsLeft(apollo).left === 0 ? "no_credits" : "refused" });
  }
  const asItIs = answer.trouble === "key_refused" || answer.trouble === "not_permitted" || answer.trouble === "rate_limited";
  return asItIs ? answer : { trouble: "lost", id: answer.id === undefined ? null : answer.id, status: answer.status };
}

// The free count of the people an ordinary search chooses from: those with a verified address.
function preview(input) {
  const answer = pageOf(provider(), filtersOf(input.definition, true), 1, 25);
  if (answer.trouble !== undefined) {
    raise(VENDOR, "counting", answer, HELP[answer.trouble]);
  }
  const sample = answer.people.filter((found) => found !== null && typeof found === "object").slice(0, 25).map((found) => {
    const raw = JSON.stringify(found);
    return {
      external_id: text(found.id, 256),
      first_name: text(found.first_name, 200),
      // The search shows a last name with its middle starred out, which is no name.
      last_name: null,
      title: text(found.title, 200),
      company: { name: found.organization ? text(found.organization.name, 200) : null, domain: null, size: null, industry: null },
      location: null,
      raw: raw.length <= RAW ? raw : null,
    };
  });
  return { result: { count: answer.total, companies: null, sample } };
}

function availability() {
  const answer = creditsLeft(provider());
  if (answer.left === null) {
    raise(VENDOR, "reading the credits", Object.assign({}, answer, { trouble: answer.trouble === "rejected" ? "refused" : answer.trouble }), HELP[answer.trouble]);
  }
  const available = answer.left >= 1;
  return {
    result: {
      available,
      reason: available ? null : "no_credits",
      detail: null,
      credits: { balance: answer.left, price_per_person: 1, currency: "credits" },
      headroom: null,
      vendor: { status: null },
    },
  };
}

// The credits for email addresses, `lead_credit` in https://docs.apollo.io/reference/view-credit-usage-stats, or the trouble.
function creditsLeft(apollo) {
  const answer = post(apollo, CREDITS, [], {});
  if (answer.trouble !== undefined) {
    return Object.assign({ left: null }, answer);
  }
  const stats = answer.json.credit_usage_stats;
  const left = stats && stats.lead_credit ? stats.lead_credit.left_over : null;
  return typeof left === "number" ? { left: Math.max(0, left) } : { left: null, trouble: "lost", id: null, status: answer.status };
}

// One page of the free search: `{ people, total }`, or the trouble.
function pageOf(apollo, filters, page, size) {
  const query = filters.concat([["page", page], ["per_page", size]]);
  if (urlOf(apollo, SEARCH, query).length > MAX_URL) {
    throw host.fail({ class: "validation", code: "definition_rejected", message: "the definition is too long for one Apollo request, so nothing was searched; name fewer titles, companies, industries or places" });
  }
  const answer = post(apollo, SEARCH, query, {});
  if (answer.trouble !== undefined) {
    return answer;
  }
  const total = answer.json.total_entries;
  return Array.isArray(answer.json.people)
    ? { people: answer.json.people, total: Number.isInteger(total) && total >= 0 ? total : null }
    : { trouble: "lost", id: null, status: answer.status };
}

// The definition as the search's query parameters.
function filtersOf(definition, verified) {
  const filters = [];
  const add = (name, values) => values.forEach((value) => filters.push([name + "[]", value]));
  if (definition.job_titles) {
    add("person_titles", distinct(definition.job_titles));
    filters.push(["include_similar_titles", false]);
  }
  add("person_seniorities", definition.seniorities || []);
  add("person_locations", distinct(definition.places || []));
  add("q_organization_domains_list", distinct((definition.company_domains || []).map((domain) => domain.replace(/^www\./i, ""))));
  add("organization_industries", distinct(definition.industries || []));
  add("organization_num_employees_ranges", (definition.company_sizes || []).map((size) => SIZES[size]));
  add("organization_locations", distinct(definition.company_places || []));
  if (verified) {
    add("contact_email_status", ["verified"]);
  }
  return filters;
}

function provider() {
  const configured = host.config("api_key");
  const value = typeof configured === "string" && configured.length > 0 ? configured : host.env("APOLLO_API_KEY");
  if (typeof value !== "string" || value.length === 0) {
    throw host.fail({ class: "permanent", code: "unauthorized", message: "neither the key api_key under Plugins:Config:apollo nor APOLLO_API_KEY names an API key" });
  }
  return {
    base: BASE,
    headers: { "x-api-key": value },
    timeout_ms: CALL_MS,
    // `error_details.code`; the bulk enrichment's own refusals still say `error_code`.
    idOf: (json) => text(json.error_details ? json.error_details.code : json.error_code, 100),
    troubleOf: (status) => STATUSES[status] || null,
  };
}

// One person of an enrichment, or null for a record without an identifier.
function personOf(record) {
  const id = text(record.id, 256);
  if (id === null) {
    return null;
  }
  const channels = [];
  const email = text(record.email, 320);
  // An address the account may not see is answered as a placeholder, email_not_unlocked@ a domain.
  if (email !== null && email.indexOf("@") > 0 && !/^email_not_unlocked/i.test(email)) {
    channels.push({ channel: "email", value: email.toLowerCase() });
  }
  const linkedin = text(record.linkedin_url, 500);
  if (linkedin !== null && /^https?:\/\/([a-z]+\.)?linkedin\.com\/in\//i.test(linkedin)) {
    channels.push({ channel: "linkedin", value: linkedin });
  }

  const company = record.organization || {};
  const domain = text(company.primary_domain, 253);
  return {
    external_id: id,
    first_name: text(record.first_name, 200),
    last_name: text(record.last_name, 200),
    title: text(record.title, 200),
    company: {
      name: text(company.name, 200),
      domain: domain === null ? null : domain.toLowerCase(),
      size: Number.isInteger(company.estimated_num_employees) ? String(company.estimated_num_employees) : null,
      industry: text(company.industry, 200),
    },
    location: text([record.city, record.state, record.country].filter((part) => text(part, 200) !== null).join(", "), 500),
    channels,
    raw: null,
  };
}

// Apollo's record without `account`, which is the user's own CRM data on the company, and without the past jobs where the
// rest is too long to keep.
function rawOf(record) {
  const kept = Object.assign({}, record);
  delete kept.account;
  let raw = JSON.stringify(kept);
  if (raw.length > RAW) {
    delete kept.employment_history;
    raw = JSON.stringify(kept);
  }
  return raw.length <= RAW ? raw : null;
}

// A value's size as the runtime counts a result: six bytes for each character its encoder escapes, one for any other.
function weigh(value) {
  const json = JSON.stringify(value);
  return json.length + 5 * json.replace(/[ !#$%()*,\-.\/0-9:;=?@A-Z\[\\\]^_a-z{|}~]+/g, "").length;
}

// The values in lower case, as Apollo's examples write them, none twice.
function distinct(values) {
  const lowered = values.map((value) => value.trim().toLowerCase());
  return lowered.filter((value, at) => lowered.indexOf(value) === at);
}

function key(name) {
  const said = text(name, 200);
  return said === null ? null : said.trim().toLowerCase();
}

function text(value, max) {
  return typeof value === "string" && value.trim().length > 0 ? Array.from(value).slice(0, max).join("") : null;
}
