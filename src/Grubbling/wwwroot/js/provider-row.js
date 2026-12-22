import { element, row } from "./dom.js";
import { modelForm } from "./model-form.js";
import { modelRow } from "./model-row.js";
import { providerForm } from "./provider-form.js";
import { deleteProvider } from "./providers.js";
import { resultLine, runChange, textButton } from "./row-actions.js";

// One AI provider in the list: its name and address, text buttons, and the models under it. Add model opens the model
// form above the list. Every change reads the list again through page.changed, so the list shows the new state.
// page is { showForm, hideForm, changed }, from settings.js.
export function providerRow(provider, page) {
  const wrapper = element("div", "provider");
  const context = { provider, page, buttons: [], result: resultLine() };

  const actions = element("div", "provider-actions");
  actions.append(
    textButton(context, "Add model", "button", addModel),
    textButton(context, "Edit", "button", editProvider),
    textButton(context, "Delete", "button button-danger", deleteWithConfirm)
  );

  wrapper.append(row(provider.name, providerLine(provider), actions), context.result);
  wrapper.append(modelList(provider, page));
  return wrapper;
}

// The address, and whether a key is saved. The key itself is never shown.
function providerLine(provider) {
  if (provider.hasKey) {
    return `${provider.baseUrl} · key saved`;
  }

  return provider.baseUrl;
}

function modelList(provider, page) {
  const list = element("div", "provider-models");
  if (provider.models.length === 0) {
    list.append(element("p", "muted", "No model yet. Add one to use this provider."));
    return list;
  }

  for (const model of provider.models) {
    list.append(modelRow(provider.id, model, page));
  }

  return list;
}

function addModel(context) {
  const { provider, page } = context;
  page.showForm(modelForm(provider.id, null, { saved: page.changed, cancel: page.hideForm }));
}

function editProvider(context) {
  const { provider, page } = context;
  page.showForm(providerForm(provider, { saved: page.changed, cancel: page.hideForm }));
}

function deleteWithConfirm(context) {
  if (!window.confirm("Delete this provider and its models?")) {
    return undefined;
  }

  return runChange(context, () => deleteProvider(context.provider.id));
}
