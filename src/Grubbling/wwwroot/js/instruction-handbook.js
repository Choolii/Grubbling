// The line on an instruction's page that links to the handbook of its device, so the user can read and add to what Grubbling
// keeps in mind about it. Nothing shows when the device is in no handbook.
import { getJson } from "./api.js";
import { element } from "./dom.js";

export function handbookLink(entityId) {
  const block = element("div");
  if (!entityId) {
    return block;
  }

  getJson("api/handbooks")
    .then(handbooks => block.replaceChildren(...linesFor(handbooks, entityId)))
    .catch(error => console.error("Could not read the handbooks.", error));

  return block;
}

function linesFor(handbooks, entityId) {
  return handbooks
    .filter(handbook => handbook.parts.some(part => part.entityId === entityId))
    .map(handbook => {
      const line = element("p", "detail-line", "Handbook: ");
      const link = element("a", "", `${handbook.name} · ${handbook.notes.length} lines to keep in mind`);
      link.href = `#settings/handbooks/${encodeURIComponent(handbook.id)}`;
      line.append(link);
      return line;
    });
}
