import { element, problemFrom } from "./dom.js";
import { formCard } from "./form-card.js";
import { labelled, numberOrNull, selectInput, textInput } from "./form-fields.js";
import { addModel, availableModels, saveModel } from "./providers.js";

const EFFORTS = [
  { value: "", label: "Default" },
  { value: "minimal", label: "Minimal" },
  { value: "low", label: "Low" },
  { value: "medium", label: "Medium" },
  { value: "high", label: "High" }
];

const PRICE_HELP = "Per million tokens, in the same currency as your electricity price. From the provider's price list. Leave empty if unknown.";

const SPEEDS = [
  { value: "", label: "Standard" },
  { value: "priority", label: "Faster (priority, costs more)" },
  { value: "flex", label: "Cheaper (flex, slower)" }
];

// Each datalist needs its own id, because a page can hold a form for a provider and one for a model at the same time.
let listCount = 0;

// The form for adding a model under a provider (model is null) or editing one. The model name can be typed, or picked
// from the names the server lists for its provider ("Load models"). handlers.saved runs after a save, handlers.cancel closes the form.
export function modelForm(providerId, model, handlers) {
  const fields = buildFields(providerId, model);
  return formCard(
    model ? "Edit model" : "Add model",
    fields.nodes,
    () => saveModelForm(providerId, model, fields, handlers),
    handlers.cancel
  );
}

// Builds every control once. The returned inputs are what saveModelForm reads when the form is sent.
function buildFields(providerId, model) {
  const name = textInput("text", model?.model ?? "", "gpt-5-mini");
  const names = element("datalist");
  names.id = `model-names-${++listCount}`;
  name.setAttribute("list", names.id);

  const loadButton = element("button", "button", "Load models");
  loadButton.type = "button";
  const loadMessage = element("div");
  loadButton.addEventListener("click", () => loadNames(providerId, names, loadButton, loadMessage));

  const loadRow = element("div", "actions");
  loadRow.append(loadButton);

  const level = selectInput(EFFORTS, model?.reasoningEffort ?? "");
  const speed = selectInput(SPEEDS, model?.speed ?? "");
  const temperature = textInput("number", model?.temperature ?? "", "");
  // Without this the browser only accepts whole numbers, and refuses 0.7.
  temperature.step = "any";
  const priceIn = priceInput(model?.priceIn);
  const priceOut = priceInput(model?.priceOut);

  const nodes = [
    labelled("Model", name, "The name the server knows the model by. Load models lists the names it has."),
    names,
    loadRow,
    loadMessage,
    labelled("Level", level, "How hard a reasoning model thinks. Higher is slower and costs more. Leave Default for models that do not reason."),
    labelled("Speed", speed, "OpenAI only. Other servers may refuse it."),
    labelled("Temperature", temperature, "Leave empty unless you know the model accepts it"),
    labelled("Price in", priceIn, PRICE_HELP),
    labelled("Price out", priceOut, PRICE_HELP)
  ];

  return { nodes, name, level, speed, temperature, priceIn, priceOut };
}

// A price is a number of money per million tokens. Empty means unknown, and a negative price is refused by the server.
function priceInput(value) {
  const input = textInput("number", value ?? "", "");
  input.step = "any";
  input.min = "0";
  return input;
}

// Fills the datalist with the names the provider's server lists. A refusal is shown under the button.
async function loadNames(providerId, names, button, message) {
  message.replaceChildren();
  button.disabled = true;
  button.textContent = "Loading…";

  try {
    const answer = await availableModels(providerId);
    if (!answer.ok) {
      message.replaceChildren(element("p", "notice notice-error", answer.error));
      return;
    }

    fillNames(names, answer.models);
    if (answer.models.length === 0) {
      message.replaceChildren(element("p", "muted", "The server lists no models."));
    }
  } catch (error) {
    message.replaceChildren(problemFrom(error));
  } finally {
    button.disabled = false;
    button.textContent = "Load models";
  }
}

function fillNames(names, modelNames) {
  const options = modelNames.map(name => {
    const option = element("option");
    option.value = name;
    return option;
  });

  names.replaceChildren(...options);
}

async function saveModelForm(providerId, model, fields, handlers) {
  const body = formBody(fields);
  if (model) {
    await saveModel(model.id, body);
  } else {
    await addModel(providerId, body);
  }

  await handlers.saved();
}

// An empty choice is sent as null, which clears the setting.
function formBody(fields) {
  return {
    model: fields.name.value,
    temperature: numberOrNull(fields.temperature.value),
    reasoningEffort: fields.level.value || null,
    speed: fields.speed.value || null,
    priceIn: numberOrNull(fields.priceIn.value),
    priceOut: numberOrNull(fields.priceOut.value)
  };
}
