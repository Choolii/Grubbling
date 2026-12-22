import { getJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { providerForm } from "./provider-form.js";
import { providerRow } from "./provider-row.js";
import { loadProviders, modelChoices } from "./providers.js";

// The AI page of Settings: the providers with their models. The built-in agents pick their model under Agents, so the page
// only points there. A form for a provider or a model opens above the providers card, and only one form is open at a time.
// The rows reach the page through this object, so they can open a form, close it, or read the list again.
const page = { showForm, hideForm, changed };

export function initAiSettings() {
  document.getElementById("add-provider").addEventListener("click", () => {
    showForm(providerForm(null, { saved: changed, cancel: hideForm }));
  });
}

export async function showAiSettings() {
  hideForm();
  await loadList();
}

// The line under AI in the Settings index: how many models there are, and which one drafts.
export async function aiStatus() {
  const [data, status] = await Promise.all([loadProviders(), getJson("api/status")]);
  const count = modelChoices(data).length;
  const models = count === 1 ? "1 model" : `${count} models`;
  if (!status.ai) {
    return count === 0 ? "No AI provider yet" : `${models} · none set for drafting`;
  }

  return `${models} · drafting with ${status.ai.model}`;
}

async function loadList() {
  try {
    const data = await loadProviders();
    document.getElementById("provider-body").replaceChildren(...providerNodes(data));
  } catch (error) {
    document.getElementById("provider-body").replaceChildren(problemFrom(error));
  }
}

function providerNodes(data) {
  if (data.providers.length === 0) {
    return [element("p", "muted", "No AI provider yet. Add one, then add a model to it. Grubbling turns your text into rules and goals with it.")];
  }

  return data.providers.map(provider => providerRow(provider, page));
}

// The form opens above the providers card, and is brought into view, because a row can be far down the page.
function showForm(card) {
  const slot = document.getElementById("provider-form-slot");
  slot.replaceChildren(card);
  slot.querySelector("input").focus();
  slot.scrollIntoView({ block: "start" });
}

function hideForm() {
  document.getElementById("provider-form-slot").replaceChildren();
}

// Called after a provider, a model or the jobs changed. The form closes and the list is read again.
async function changed() {
  hideForm();
  await loadList();
}
