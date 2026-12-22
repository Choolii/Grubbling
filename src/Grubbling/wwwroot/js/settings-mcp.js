import { getJson, postJson, putJson, remove } from "./api.js";
import { element, problemFrom } from "./dom.js";

// The MCP page under Settings: the switch, and the clients that may connect. Each client has its own token, which is shown
// once, when it is made. Removing a client stops its token at once and leaves the others working.

export async function mcpStatus() {
  return statusText(await getJson("api/mcp"));
}

export async function showMcpSettings() {
  const body = document.getElementById("mcp-settings-body");
  try {
    body.replaceChildren(...pageNodes(await getJson("api/mcp"), body));
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

// Draws the page again from the server's answer, after a client is added, given a new token or removed.
async function redraw(body, shownToken) {
  const view = await getJson("api/mcp");
  body.replaceChildren(...pageNodes(view, body, shownToken));
}

function pageNodes(view, body, shownToken = null) {
  const enabled = document.createElement("input");
  enabled.type = "checkbox";
  enabled.checked = view.enabled;
  enabled.setAttribute("aria-label", "Enable the MCP endpoint");

  const enableLabel = element("label", "check-row");
  enableLabel.append(enabled, element("span", null, "Enable the MCP endpoint"));

  const enableFeedback = element("div", "card-feedback");
  const save = element("button", "button button-filled", "Save");
  save.type = "button";
  save.addEventListener("click", () => saveEnabled(enabled, save, enableFeedback));
  const enableActions = element("div", "actions");
  enableActions.append(save);

  const clientFeedback = element("div", "card-feedback");
  const clients = view.clients.length === 0
    ? [element("p", "muted", "No client yet. Add one before enabling MCP.")]
    : view.clients.map(client => clientRow(client, body, clientFeedback));

  return [
    element("p", null, statusText(view)),
    enableLabel,
    enableActions,
    enableFeedback,
    element("p", "section-label", "Clients"),
    element("p", "muted", "Give each assistant that connects its own client, so you can see when it last connected and take it away on its own. A client only reads until you tick \"May change\". Then it can do what you can do on these pages, except AI providers, MCP itself and approving an agent's device actions, and each change shows on the timeline."),
    ...clients,
    ...(shownToken ? tokenNodes(shownToken) : []),
    addClientForm(body, clientFeedback),
    clientFeedback,
    element("p", "section-label", "Connection"),
    element("p", "muted", `Streamable HTTP endpoint: /mcp on add-on port ${view.port}, with the client's token as a bearer token. The port is unpublished by default; publish it in Home Assistant's add-on Network settings only on a network the assistant can reach.`),
    element("p", "muted", "Use HTTPS when the connection crosses an untrusted network.")
  ];
}

function clientRow(client, body, feedback) {
  const row = element("div", "mcp-client");
  const main = element("span", "agent-row-main");
  main.append(element("span", "agent-row-name", client.name), element("span", "agent-row-line", usedText(client)));

  const newToken = element("button", "button", "New token");
  newToken.type = "button";
  newToken.addEventListener("click", () => act(
    `Give ${client.name} a new token? Its current token stops working at once.`,
    () => postJson(`api/mcp/clients/${encodeURIComponent(client.id)}/token`),
    body, feedback, newToken));

  const removeButton = element("button", "button button-danger", "Remove");
  removeButton.type = "button";
  removeButton.addEventListener("click", () => act(
    `Remove ${client.name}? Its token stops working at once.`,
    () => remove(`api/mcp/clients/${encodeURIComponent(client.id)}`),
    body, feedback, removeButton));

  const buttons = element("span", "actions");
  buttons.append(newToken, removeButton);
  row.append(main, canChangeBox(client, feedback), buttons);
  return row;
}

// The right to change Grubbling: off by default, so a new client only reads. Each change it makes shows on the timeline.
function canChangeBox(client, feedback) {
  const box = document.createElement("input");
  box.type = "checkbox";
  box.checked = client.canChange;
  box.setAttribute("aria-label", `Let ${client.name} change Grubbling`);
  box.addEventListener("change", async () => {
    box.disabled = true;
    try {
      await putJson(`api/mcp/clients/${encodeURIComponent(client.id)}`, { canChange: box.checked });
    } catch (error) {
      box.checked = !box.checked;
      feedback.replaceChildren(problemFrom(error));
    } finally {
      box.disabled = false;
    }
  });

  const label = element("label", "check-row");
  label.append(box, element("span", null, "May change"));
  return label;
}

// Asks first, then calls the server and draws the page again. A new token is shown under the list.
async function act(question, call, body, feedback, button) {
  if (!window.confirm(question)) {
    return;
  }

  button.disabled = true;
  try {
    const result = await call();
    await redraw(body, result?.token ? result : null);
  } catch (error) {
    button.disabled = false;
    feedback.replaceChildren(problemFrom(error));
  }
}

function addClientForm(body, feedback) {
  const name = document.createElement("input");
  name.className = "field";
  name.type = "text";
  name.maxLength = 40;
  name.placeholder = "Name, such as Hermes or Claude Code";
  name.setAttribute("aria-label", "Name of the new client");

  const add = element("button", "button", "Add client");
  add.type = "button";
  add.addEventListener("click", async () => {
    add.disabled = true;
    try {
      const result = await postJson("api/mcp/clients", { name: name.value });
      await redraw(body, result);
    } catch (error) {
      add.disabled = false;
      feedback.replaceChildren(problemFrom(error));
    }
  });

  const form = element("div", "actions");
  form.append(name, add);
  return form;
}

// The token of a client that was just made or given a new one. It is shown this once.
function tokenNodes(result) {
  const token = document.createElement("input");
  token.className = "field";
  token.type = "text";
  token.readOnly = true;
  token.autocomplete = "off";
  token.value = result.token;
  token.setAttribute("aria-label", `Token for ${result.client.name}`);

  return [
    element("p", "notice", `Copy the token for ${result.client.name} now. Grubbling will not show it again.`),
    token
  ];
}

async function saveEnabled(enabled, button, feedback) {
  button.disabled = true;
  feedback.replaceChildren();
  try {
    const view = await putJson("api/mcp", { enabled: enabled.checked });
    feedback.replaceChildren(element("p", "muted", statusText(view)));
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
  } finally {
    button.disabled = false;
  }
}

function usedText(client) {
  const made = `Added ${new Date(client.createdUtc).toLocaleDateString()}`;
  const used = client.lastUsedUtc ? `last connected ${new Date(client.lastUsedUtc).toLocaleString()}` : "never connected";
  return `${made}, ${used}`;
}

function statusText(view) {
  const count = view.clients.length === 1 ? "1 client" : `${view.clients.length} clients`;
  return view.enabled ? `MCP is enabled, ${count}.` : `MCP is disabled, ${count}.`;
}
