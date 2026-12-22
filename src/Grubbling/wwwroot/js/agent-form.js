// The form for a new agent and for editing one. The API answers 400 with the reason, and formCard shows it above the buttons,
// with every field still filled in. A new agent opens on its own route; an edit replaces the agent's page in place.
import { element } from "./dom.js";
import { formCard } from "./form-card.js";
import { labelled, numberOrNull, selectInput, textInput } from "./form-fields.js";
import { loadProviders, modelChoices } from "./providers.js";
import {
  createAgent,
  loadActServices,
  loadAgents,
  loadAgentTools,
  loadAreaNames,
  loadDevices,
  loadEntityAreas,
  loadInstructionChoices,
  loadNotifyServices,
  saveAgent
} from "./agent-api.js";
import { backLink, fieldBlock, renderView } from "./agent-view.js";
import { scheduleEditor } from "./agent-schedule-form.js";
import { cronEditor } from "./agent-cron-form.js";
import { eventEditor } from "./agent-event-form.js";
import { scopeEditor } from "./agent-scope-form.js";
import { toolsEditor } from "./agent-tools-form.js";
import { notifyEditor } from "./agent-notify-form.js";
import { actEditor } from "./agent-act-form.js";

const LIST_HASH = "#agents";

export async function showNewForm() {
  const handlers = {
    saved: agent => {
      location.hash = `${LIST_HASH}/${encodeURIComponent(agent.id)}`;
    },
    cancel: () => {
      location.hash = LIST_HASH;
    }
  };

  renderView(backLink("‹ Agents", LIST_HASH), await agentForm(null, handlers));
}

// The edit form for one agent. Both Save and Cancel go back through the callback, to the agent's profile.
export async function showEditForm(agent, showPage) {
  renderView(backLink("‹ Agents", LIST_HASH), await agentForm(agent, { saved: showPage, cancel: showPage }));
}

async function agentForm(agent, handlers) {
  const [tools, providers, areas, devices, services, actServices, instructions, entityAreas, views] = await Promise.all([
    loadAgentTools(),
    loadProviders(),
    loadAreaNames(),
    loadDevices(),
    loadNotifyServices(),
    loadActServices(),
    loadInstructionChoices(),
    loadEntityAreas(),
    loadAgents()
  ]);

  // An agent cannot start itself, so the agent being edited is not offered for "another agent finished a run".
  const agents = views.map(view => view.agent).filter(item => item.id !== agent?.id);
  const fields = buildFields(agent, {
    tools,
    providers,
    areas,
    devices,
    services,
    actServices,
    instructions,
    entityAreas,
    agents
  });
  return formCard(
    agent ? "Edit agent" : "New agent",
    fields.nodes,
    () => save(agent, fields, handlers),
    handlers.cancel
  );
}

// Every control is built once. The returned editors and inputs are what save() reads.
function buildFields(agent, lists) {
  const name = textInput("text", agent?.name ?? "", "Bastustugevakten");
  const mission = element("textarea", "field");
  mission.rows = 5;
  mission.value = agent?.mission ?? "";

  const model = selectInput(modelOptions(lists.providers, agent?.modelId), agent?.modelId ?? "");
  const schedule = scheduleEditor(agent?.schedule ?? []);
  const events = eventEditor(agent?.events ?? [], lists.devices, lists.agents);
  const scope = scopeEditor(agent?.scope ?? { wholeHome: false, areas: [], entityIds: [] }, lists.areas);
  const chosen = chosenTools(agent, lists.tools);
  const notify = notifyEditor(agent?.notifyTargets ?? [], lists.services);
  notify.showFor(chosen);
  const act = actEditor(agent, lists.devices, lists.actServices, lists.instructions, lists.entityAreas, () => scope.read());
  act.showFor(chosen);
  const toolList = toolsEditor(lists.tools, chosen, toolNames => {
    notify.showFor(toolNames);
    act.showFor(toolNames);
  });
  const runsPerDay = textInput("number", agent ? String(agent.maxRunsPerDay) : "", "24");
  const toolCalls = textInput("number", agent ? String(agent.maxToolCalls) : "", "15");

  const cron = cronEditor(agent?.cron ?? null, () => numberOrNull(runsPerDay.value));

  const nodes = [
    labelled("Name", name, "A short name, as it shows in the list and on the timeline."),
    labelled("Mission", mission, "What the agent should look at and when to speak up, in your own words."),
    labelled("Model", model, "The AI that runs this agent. Same as drafting uses the drafting model."),
    fieldBlock(
      "When it runs",
      "An agent runs at set times, when something happens, or when you press Run now.",
      whenNode(schedule, cron, events)
    ),
    fieldBlock("What it may see", "The agent's read tools see only this.", scope.node),
    fieldBlock("Tools", "The agent can use only the tools that are ticked.", toolsNode(toolList.node, notify.node)),
    act.node,
    limitsRow(runsPerDay, toolCalls)
  ];

  return { nodes, name, mission, model, schedule, cron, events, scope, toolList, notify, act, runsPerDay, toolCalls };
}

// The tool boxes, then the notify services under them, which show only while the notify tool is ticked.
function toolsNode(toolBoxes, notifyBox) {
  const node = element("div");
  node.append(toolBoxes, notifyBox);
  return node;
}

// The times, the folded cron section, then the events under their own caption, so the kinds of trigger read as one part of the form.
function whenNode(schedule, cron, events) {
  const node = element("div");
  node.append(schedule.node, cron.node, element("p", "form-label", "Or when something happens"), events.node);
  return node;
}

// A new agent starts with the read tools ticked. An edit keeps the tools the agent has.
function chosenTools(agent, tools) {
  if (agent) {
    return agent.tools;
  }

  return tools.filter(tool => tool.level === "read").map(tool => tool.name);
}

// The two limits sit side by side. An empty field is sent as null, so the server uses its own default.
function limitsRow(runsPerDay, toolCalls) {
  const row = element("div", "limit-row");
  row.append(
    labelled("Runs per day", runsPerDay, "Scheduled runs. A run you ask for by hand is not counted."),
    labelled("Tool calls per run", toolCalls, "The calls one run may make before it writes its summary.")
  );

  return fieldBlock("Limits", "Empty means the default.", row);
}

// The first choice is the drafting model, written as "Same as drafting", which the server reads as no model. A model that
// was deleted is still listed, so the form does not quietly switch the agent to another one. The server refuses to save it
// until the user picks a model that exists.
function modelOptions(providers, currentId) {
  const choices = modelChoices(providers).map(choice => ({ value: choice.id, label: choice.label }));
  const options = [{ value: "", label: "Same as drafting" }, ...choices];
  if (currentId && !choices.some(choice => choice.value === currentId)) {
    options.push({ value: currentId, label: "(missing model)" });
  }

  return options;
}

// The saved agent is passed on, so a new one can be opened by its id.
async function save(agent, fields, handlers) {
  const body = formBody(fields);
  const view = agent ? await saveAgent(agent.id, body) : await createAgent(body);
  handlers.saved(view.agent);
}

function formBody(fields) {
  return {
    name: fields.name.value,
    mission: fields.mission.value,
    modelId: fields.model.value || null,
    schedule: fields.schedule.read(),
    cron: fields.cron.read(),
    events: fields.events.read(),
    scope: fields.scope.read(),
    tools: fields.toolList.read(),
    notifyTargets: fields.notify.read(),
    ...fields.act.read(),
    maxRunsPerDay: numberOrNull(fields.runsPerDay.value),
    maxToolCalls: numberOrNull(fields.toolCalls.value)
  };
}
