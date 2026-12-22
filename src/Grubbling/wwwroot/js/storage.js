import { getJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { keeperPanel } from "./storage-keeper.js";
import { requestsPanel } from "./storage-requests.js";
import { summaryPanel } from "./storage-summary.js";
import { savedPanel } from "./storage-saved.js";
import { entityTable } from "./storage-table.js";

// The storage page: the disk and its trend, what waits for the user's answer, what is saved, and every entity.
export async function showStorage() {
  const root = document.getElementById("storage-table");
  root.replaceChildren(element("p", "muted", "Loading…"));
  try {
    const [summary, entities, requests, keeper] = await Promise.all([
      getJson("api/storage/summary"),
      getJson("api/storage/entities"),
      requestsPanel(),
      keeperPanel()
    ]);

    // A request made from "What is saved" redraws only "Waiting for your answer", so the open devices and the list of
    // entities to stop saving stay as they are.
    let waiting = requests;
    const saved = savedPanel(entities, async () => {
      const fresh = await requestsPanel();
      waiting.replaceWith(fresh);
      waiting = fresh;
    });

    const table = element("div", "card-body");
    root.replaceChildren(
      cardOf(summaryPanel(summary)),
      cardOf(requests, keeper),
      cardOf(introText(), saved),
      cardWith(table));
    entityTable(entities, table);
  } catch (error) {
    root.replaceChildren(problemFrom(error));
  }
}

function cardOf(...nodes) {
  const body = element("div", "card-body");
  body.append(...nodes);
  return cardWith(body);
}

function cardWith(body) {
  const card = element("section", "card");
  card.append(body);
  return card;
}

// Says what the page is for and how to use it, since the table alone does not.
function introText() {
  const box = element("div", "storage-intro");
  box.append(
    element("p", "", "Home Assistant's recorder saves every state change. Entities that change often fill the disk."),
    element("p", "muted", "\"What is saved\" shows the devices that write the most, what each costs, and what you can do about it. The table further down lists every entity, to clear old history or pick many at once. Nothing is disabled or cleared until you approve it under \"Waiting for your answer\".")
  );
  return box;
}
