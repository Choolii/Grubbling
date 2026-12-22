import { getJson, postJson, putJson } from "./api.js";

// The calls the price sensor makes from the Settings and Today pages. The recipe comes from the AI, and the server proves it
// before it is saved. These pages only send and show what the server answers.

export function loadHome() {
  return getJson("api/home");
}

// The answer is { ok, recipe, preview, error }. ok false carries the reason in error.
export function learnSensor(entityId) {
  return postJson("api/prices/learn", { entityId });
}

// The server proves the recipe again before it saves it, so a recipe shown in a preview is still checked.
export function useLearnedSensor(entityId, recipe) {
  return putJson("api/home/price-sensor", { entityId, recipe });
}

// The Settings checkbox. Learning reads the integration's documentation only while this is on.
export function setOnlineLookup(allow) {
  return putJson("api/prices/online-lookup", { allow });
}

// The price area for the forecast, such as "SE3". An empty zone turns the forecast off.
export function setForecastZone(zone) {
  return putJson("api/prices/forecast", { zone });
}

export function dismissNotice(id) {
  return postJson(`api/prices/notice/${encodeURIComponent(id)}/dismiss`);
}
