import { getJson, postJson } from "./api.js";

// The calls the inventory page and the Home card make. Each answer is the whole inventory, so a page is drawn from one reply.
export function loadInventory() {
  return getJson("api/inventory");
}

export function startInventory() {
  return postJson("api/inventory/start");
}

export function answerInventory(text) {
  return postJson("api/inventory/answer", { text });
}

export function approveGroup(index) {
  return postJson(`api/inventory/groups/${index}/approve`);
}

export function dismissGroup(index) {
  return postJson(`api/inventory/groups/${index}/dismiss`);
}

export function approveAll() {
  return postJson("api/inventory/approve-all");
}
