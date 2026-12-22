import { element } from "./dom.js";
import { formCard } from "./form-card.js";
import { labelled, numberOrNull, textInput } from "./form-fields.js";
import { addProvider, saveProvider } from "./providers.js";

const DEFAULT_TIMEOUT_SECONDS = 120;

// The form for adding a provider (provider is null) or editing one. The API answers 400 with the reason, and the
// reason is shown in the form. handlers.saved runs after a save. handlers.cancel closes the form.
export function providerForm(provider, handlers) {
  const fields = buildFields(provider);
  return formCard(
    provider ? "Edit provider" : "Add provider",
    fields.nodes,
    () => saveForm(provider, fields, handlers),
    handlers.cancel
  );
}

// Builds every control once. The returned inputs are what saveForm reads when the form is sent.
function buildFields(provider) {
  const name = textInput("text", provider?.name ?? "", "OpenAI");
  const baseUrl = textInput("text", provider?.baseUrl ?? "", "https://api.openai.com/v1");
  const apiKey = apiKeyInput(provider);
  const removeKey = provider?.hasKey ? removeKeyRow() : null;
  const timeout = textInput("number", provider?.timeoutSeconds ?? DEFAULT_TIMEOUT_SECONDS, "");

  const addressNote = element("p", "form-note", "Changing the address removes the saved key, unless you type a new one.");
  addressNote.hidden = true;
  if (provider?.hasKey) {
    baseUrl.addEventListener("input", () => {
      addressNote.hidden = baseUrl.value.trim() === provider.baseUrl;
    });
  }

  const nodes = [
    labelled("Name", name),
    labelled("Address", baseUrl, "OpenAI, or Ollama at http://<host>:11434/v1"),
    addressNote,
    labelled("API key", apiKey)
  ];

  // The checkbox only exists when a key is saved, and it sits right under the key it removes.
  if (removeKey) {
    nodes.push(removeKey.label);
  }

  nodes.push(labelled("Timeout in seconds", timeout, "Local models are slow, so they need more time"));

  return { nodes, name, baseUrl, apiKey, removeKey, timeout };
}

// The key is never shown, not even on edit. The placeholder only says whether one is saved.
function apiKeyInput(provider) {
  const input = element("input", "field");
  input.type = "password";
  input.autocomplete = "off";
  if (provider?.hasKey) {
    input.placeholder = "Saved — leave empty to keep it";
  }

  return input;
}

function removeKeyRow() {
  const label = element("label", "check-row");
  const box = element("input");
  box.type = "checkbox";
  label.append(box, element("span", null, "Remove saved key"));
  return { label, box };
}

async function saveForm(provider, fields, handlers) {
  const body = formBody(fields);
  if (provider) {
    await saveProvider(provider.id, body);
  } else {
    await addProvider(body);
  }

  await handlers.saved();
}

function formBody(fields) {
  return {
    name: fields.name.value,
    baseUrl: fields.baseUrl.value,
    apiKey: apiKeyValue(fields),
    timeoutSeconds: numberOrNull(fields.timeout.value)
  };
}

// null keeps the saved key, which is what an empty field means on edit. "" removes it, which the checkbox asks for.
// A typed value replaces it. The checkbox wins over a typed key, so the user can always remove the saved one.
function apiKeyValue(fields) {
  if (fields.removeKey?.box.checked) {
    return "";
  }

  return fields.apiKey.value || null;
}
