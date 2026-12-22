import { getJson } from "./api.js";
import { element } from "./dom.js";
import { swap } from "./keep-focus.js";
import { formatWhen } from "./time.js";

// The Days ahead card on the Home tab: the AI's look at the coming days, from the published prices and the forecast.
// It changes no device; the day plan reads it.
export async function fillDaysAhead(body) {
  const look = await getJson("api/days-ahead");
  if (look === null) {
    swap(body, [element("p", "muted", "Made with the day plan, once there is a price forecast.")]);
    return;
  }

  const tiles = element("ul", "outlook-days");
  tiles.append(...look.days.map(dayTile));

  const lines = [element("p", look.fromAi ? "outlook-summary" : "muted", look.summary), tiles];
  for (const day of look.days.filter(day => day.note)) {
    const note = element("p", "outlook-note muted");
    note.append(element("strong", undefined, day.name), ` ${day.note}`);
    lines.push(note);
  }

  lines.push(element("p", "outlook-made muted", `Made ${formatWhen(new Date(look.madeAtUtc))} · ${look.trigger}`));
  swap(body, lines);
}

// A forecast day says it is a guess, and an unsure one says so too.
function dayTile(day) {
  const source = day.published ? "Published prices" : day.sure ? "Forecast" : "Forecast, unsure";
  const tile = element("li", `outlook-day outlook-${day.kind}`);
  tile.append(
    element("span", "outlook-name", day.name),
    element("span", "outlook-kind", day.kind.charAt(0).toUpperCase() + day.kind.slice(1)),
    element("span", "outlook-source muted", source)
  );
  return tile;
}
