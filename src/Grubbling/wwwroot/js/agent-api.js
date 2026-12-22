import { getJson, postJson, putJson, remove } from "./api.js";
import { allDevices } from "./devices.js";

// The calls the Agents page makes. Every id goes into the URL encoded, the same as the other pages do.

export function loadAgents() {
  return getJson("api/agents");
}

export function loadAgent(id) {
  return getJson(`api/agents/${encodeURIComponent(id)}`);
}

export function loadAgentTools() {
  return getJson("api/agents/tools");
}

// The five AI jobs, listed with the agents. The server reads them from its stores, so this never waits for the AI.
export function loadBuiltInAgents() {
  return getJson("api/agents/built-in");
}

export function loadRuns(id) {
  return getJson(`api/agents/${encodeURIComponent(id)}/runs`);
}

export function loadRun(id, runId) {
  return getJson(`api/agents/${encodeURIComponent(id)}/runs/${encodeURIComponent(runId)}`);
}

export function createAgent(form) {
  return postJson("api/agents", form);
}

// The agents written ready for any home. Adding one makes an ordinary agent from the server's mission, tools and schedule.
export function loadReadyMadeAgents() {
  return getJson("api/agents/ready-made");
}

export function addReadyMadeAgent(key) {
  return postJson(`api/agents/ready-made/${encodeURIComponent(key)}`);
}

export function saveAgent(id, form) {
  return putJson(`api/agents/${encodeURIComponent(id)}`, form);
}

export function deleteAgent(id) {
  return remove(`api/agents/${encodeURIComponent(id)}`);
}

export function pauseAgent(id) {
  return postJson(`api/agents/${encodeURIComponent(id)}/pause`);
}

export function resumeAgent(id) {
  return postJson(`api/agents/${encodeURIComponent(id)}/resume`);
}

// The run waits for its answer, which can take up to two minutes. The caller shows that while it waits.
export function runAgent(id) {
  return postJson(`api/agents/${encodeURIComponent(id)}/run`);
}

// A look back now. It is a real run that writes the agent's notes, and it waits for its answer like runAgent.
export function reviewAgent(id) {
  return postJson(`api/agents/${encodeURIComponent(id)}/review`);
}

// The area names the scope can pick from. The server reads them from Home Assistant, the same names the agent's tools match.
export function loadAreaNames() {
  return getJson("api/agents/areas");
}

// The notify services Home Assistant has, by full name. When they cannot be read, the form still opens with none to pick,
// and the reason goes to the console.
export async function loadNotifyServices() {
  try {
    return await getJson("api/agents/notify-services");
  } catch (error) {
    console.error("Could not read the notify services. No one can be picked for the notifications yet.", error);
    return [];
  }
}

// The open suggestions of all agents, for the Home card.
export function loadSuggestions() {
  return getJson("api/agents/suggestions");
}

// Marks a suggestion used. For a note, the server saves it into the home's memory first.
export function useSuggestion(id) {
  return postJson(`api/agents/suggestions/${encodeURIComponent(id)}/use`);
}

export function dismissSuggestion(id) {
  return postJson(`api/agents/suggestions/${encodeURIComponent(id)}/dismiss`);
}

// The room of each device by entity id, from Home Assistant's areas, which is what the server checks an agent's scope against.
export function loadEntityAreas() {
  return getJson("api/agents/entity-areas");
}

// The services an agent may call, by domain, from the server's one table. The act part of the form builds its choices from it.
export function loadActServices() {
  return getJson("api/agents/act-services");
}

// The user's instructions, which an agent may be allowed to pause or resume.
export function loadInstructionChoices() {
  return getJson("api/instructions");
}

// The requests the agents made that wait for the user, for the Home card.
export function loadWaitingActions() {
  return getJson("api/agents/actions");
}

export function approveAction(id) {
  return postJson(`api/agents/actions/${encodeURIComponent(id)}/approve`);
}

export function rejectAction(id) {
  return postJson(`api/agents/actions/${encodeURIComponent(id)}/reject`);
}

// The next runs of a cron expression, and how many it makes a day. The form asks as the expression is typed.
export function loadCronPreview(expression) {
  return getJson(`api/agents/cron/preview?expression=${encodeURIComponent(expression)}`);
}

// The AI's cron expression for the words the user wrote. The answer can take a while, so the form says it is asking.
export function askCron(text) {
  return postJson("api/agents/cron/suggest", { text });
}

// The devices of the home, for the suggestions of an event's device. When Home Assistant cannot give them, the field is
// plain text, so the form still opens and the user types the id.
export async function loadDevices() {
  try {
    return allDevices(await getJson("api/home"));
  } catch (error) {
    console.error("Could not read the devices. The event's device is typed in.", error);
    return [];
  }
}
