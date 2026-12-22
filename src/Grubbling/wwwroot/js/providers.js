import { getJson, postJson, putJson, remove } from "./api.js";

// The calls the Settings tab and the Instructions tab make on the AI providers, their models and the jobs.
// The API never returns a key. A form sends one only when the user typed it.

export function loadProviders() {
  return getJson("api/providers");
}

export function addProvider(form) {
  return postJson("api/providers", form);
}

export function saveProvider(id, form) {
  return putJson(`api/providers/${encodeURIComponent(id)}`, form);
}

export function deleteProvider(id) {
  return remove(`api/providers/${encodeURIComponent(id)}`);
}

export function availableModels(providerId) {
  return getJson(`api/providers/${encodeURIComponent(providerId)}/available-models`);
}

export function addModel(providerId, form) {
  return postJson(`api/providers/${encodeURIComponent(providerId)}/models`, form);
}

export function saveModel(modelId, form) {
  return putJson(`api/models/${encodeURIComponent(modelId)}`, form);
}

export function deleteModel(modelId) {
  return remove(`api/models/${encodeURIComponent(modelId)}`);
}

export function testModel(modelId) {
  return postJson(`api/models/${encodeURIComponent(modelId)}/test`);
}

// An empty learning, review, plan or inventory model means "same as drafting", so it is sent as null.
export function saveJobs(draftModelId, learnModelId, reviewModelId, planModelId, inventoryModelId) {
  return putJson("api/ai-jobs", { draftModelId, learnModelId, reviewModelId, planModelId, inventoryModelId });
}

// Every model of every provider, as one list of choices. The label names the provider and the model.
export function modelChoices(data) {
  const choices = [];
  for (const provider of data.providers) {
    for (const model of provider.models) {
      choices.push({ id: model.id, label: `${provider.name} · ${model.model}` });
    }
  }

  return choices;
}
