// The Agents tab: the list, and the routes inside it. "#agents" is the list, "new" is the form for
// a new agent, "<id>/edit" is the form for one agent, "<id>/runs/<runId>" is one run, and "built-in/<job>" is one built-in
// agent. "<id>" goes on to the agent's profile on the Messages tab, which is its one page.
// Each route is drawn when the hash changes, so a reload on any of them shows the same view.
import { problemFrom } from "./dom.js";
import { loadAgent } from "./agent-api.js";
import { backLink, renderView } from "./agent-view.js";
import { showList } from "./agent-list.js";
import { showEditForm, showNewForm } from "./agent-form.js";
import { profileHash } from "./agent-profile.js";
import { showRunPage } from "./agent-run.js";
import { showBuiltInAgent } from "./agent-built-in.js";

// The route a rest of the hash names. Anything unknown shows the list, so no hash leads to an empty page.
export function agentRoute(rest) {
  const parts = rest.split(/\//).filter(part => part !== "");
  if (parts.length === 0) {
    return { page: "list" };
  }

  if (parts.length === 1 && parts[0] === "new") {
    return { page: "new" };
  }

  if (parts.length === 1) {
    return { page: "agent", id: parts[0] };
  }

  if (parts.length === 2 && parts[1] === "edit") {
    return { page: "edit", id: parts[0] };
  }

  if (parts.length === 2 && parts[0] === "built-in") {
    return { page: "built-in", job: parts[1] };
  }

  if (parts.length === 3 && parts[1] === "runs") {
    return { page: "run", id: parts[0], runId: parts[2] };
  }

  return { page: "list" };
}

export async function showAgents(rest) {
  const route = agentRoute(rest);
  try {
    await drawRoute(route);
  } catch (error) {
    const back = route.page === "list" ? [] : [backLink("‹ Agents", "#agents")];
    renderView(...back, problemFrom(error));
  }
}

async function drawRoute(route) {
  if (route.page === "new") {
    await showNewForm();
    return;
  }

  // replace, so Back from the profile does not land here and bounce to the profile again.
  if (route.page === "agent") {
    location.replace(profileHash(route.id));
    return;
  }

  if (route.page === "edit") {
    await showAgentEdit(route.id);
    return;
  }

  if (route.page === "run") {
    await showRunPage(route.id, route.runId);
    return;
  }

  if (route.page === "built-in") {
    await showBuiltInAgent(route.job);
    return;
  }

  await showList();
}

// Save and Cancel both go back to the profile, where Edit was pressed.
async function showAgentEdit(id) {
  const view = await loadAgent(id);
  await showEditForm(view.agent, () => {
    location.hash = profileHash(id);
  });
}
