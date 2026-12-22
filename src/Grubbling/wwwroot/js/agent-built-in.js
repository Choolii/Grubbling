// The built-in agents: the five AI jobs, listed with the user's agents. Their model can be changed here, and their last run is
// shown. They cannot be deleted or given tools, because the code depends on them.
import { chip, element, problemFrom } from "./dom.js";
import { selectInput } from "./form-fields.js";
import { loadProviders, modelChoices, saveJobs } from "./providers.js";
import { loadBuiltInAgents } from "./agent-api.js";
import { backLink, renderView, sectionBlock } from "./agent-view.js";
import { crewCard, crewLine } from "./agent-crew.js";
import { grubNode, kindOf } from "./grub.js";
import { runWhen } from "./agent-text.js";

const LIST_HASH = "#agents";
const DRAFT = "Draft";
const SAME_AS_DRAFTING = "";
const CANNOT_NOTE = "Built-in agents cannot be deleted or given other tools. Their work is checked by code as always.";

// The save names each job's pick by its own field, as the server keeps them.
const PICK_FIELDS = {
  Draft: "draftModelId",
  Learn: "learnModelId",
  Review: "reviewModelId",
  Plan: "planModelId",
  Inventory: "inventoryModelId"
};

// One card of the Agents list: the name, what the job does, when it runs and when it last ran.
export function builtInCard(entry, now = new Date()) {
  const last = entry.lastRunUtc ? `${entry.lastRunText} ${runWhen(new Date(entry.lastRunUtc), now)}` : entry.lastRunText;
  return crewCard({
    href: `${LIST_HASH}/built-in/${encodeURIComponent(entry.job)}`,
    kind: kindOf({ job: entry.job }),
    name: entry.name,
    lines: [
      crewLine("crew-what", entry.what),
      crewLine("crew-fact", entry.when),
      crewLine("crew-fact crew-last", `Last: ${last}`)
    ]
  });
}

// The page of one built-in agent. Each save draws the page again, so the model it now uses is what the page shows.
export async function showBuiltInAgent(job) {
  const [entries, providers] = await Promise.all([loadBuiltInAgents(), loadProviders()]);
  const entry = entries.find(item => item.job === job);
  if (!entry) {
    renderView(backLink("‹ Agents", LIST_HASH), element("p", "muted", "There is no built-in agent with that name."));
    return;
  }

  const card = element("section", "card card-wide");
  card.append(headerNode(entry), bodyNode(entry, providers));
  renderView(backLink("‹ Agents", LIST_HASH), card);
}

function headerNode(entry) {
  const header = element("div", "card-header");
  const chips = element("div", "page-chips");
  chips.append(chip("Built in", "neutral"));

  const who = element("div", "who");
  who.append(grubNode(kindOf({ job: entry.job }), "awake", 48), element("h2", "card-title", entry.name));

  header.append(who, chips);
  return header;
}

function bodyNode(entry, providers) {
  const body = element("div", "card-body");
  body.append(
    element("p", "detail-line", entry.what),
    sectionBlock("When it runs", [element("p", "detail-line", entry.when)]),
    sectionBlock("Model", modelNodes(entry, providers)),
    sectionBlock("Last run", lastRunNodes(entry)),
    element("p", "muted", CANNOT_NOTE)
  );

  return body;
}

// The Drafting job always names a model. The other jobs can say "Same as drafting", as they did on Settings → AI.
function modelNodes(entry, providers) {
  const choices = modelChoices(providers);
  if (choices.length === 0) {
    return [element("p", "muted", "Add a provider and a model under Settings → AI first.")];
  }

  const options = choices.map(choice => ({ value: choice.id, label: choice.label }));
  const picks = entry.job === DRAFT ? options : [{ value: SAME_AS_DRAFTING, label: "Same as drafting" }, ...options];
  const select = selectInput(picks, entry.modelId ?? SAME_AS_DRAFTING);

  const feedback = element("div", "card-feedback");
  select.addEventListener("change", () => pickModel(entry, select.value, providers, feedback));
  return [select, element("p", "muted", usesWords(entry)), feedback];
}

function usesWords(entry) {
  return entry.modelName ? `Now uses ${entry.modelName}.` : "No model is set.";
}

// Saves the five picks, with this job's changed. A refusal from the server is shown under the select.
async function pickModel(entry, value, providers, feedback) {
  feedback.replaceChildren();
  const jobs = { ...providers.jobs, [PICK_FIELDS[entry.job]]: value || null };
  try {
    await saveJobs(jobs.draftModelId, jobs.learnModelId, jobs.reviewModelId, jobs.planModelId, jobs.inventoryModelId);
    await showBuiltInAgent(entry.job);
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
  }
}

function lastRunNodes(entry) {
  const when = entry.lastRunUtc ? runWhen(new Date(entry.lastRunUtc), new Date()) : null;
  const text = when ? `${when} · ${entry.lastRunText}` : entry.lastRunText;
  return [element("p", "detail-line", text), seeWorkLink(entry.link)];
}

// The page that shows what the job did. The server names it for each job.
function seeWorkLink(href) {
  const link = element("a", "agent-link", "See its work");
  link.href = href;
  return link;
}
