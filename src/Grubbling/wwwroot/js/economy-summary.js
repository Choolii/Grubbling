import { element } from "./dom.js";
import { countText, kwhText, moneyText } from "./economy-format.js";

// The summary card: what the AI cost and how often it ran, what the goals saved, how well the adjusted devices' energy
// was timed, and the net of them. Net is only known when all are, and the words say why a figure is missing.
export function fillSummary(economy) {
  const body = document.getElementById("economy-summary");
  const ai = economy.ai.total;
  const { currency } = economy;

  body.replaceChildren(
    stat("Net", moneyText(economy.net, currency, "unknown"), netNote(economy.adjustments.withoutSensor.length)),
    stat("Goals saved", moneyText(economy.goals.saved, currency, economy.goals.checks === 0 ? "no goal has run" : "no figure yet")),
    stat(
      "Timing of adjusted devices",
      moneyText(economy.adjustments.moved, currency, "no figure yet"),
      kwhText(economy.adjustments.kwh)
    ),
    stat("AI cost", moneyText(ai.cost, currency, "unknown — add prices to your AI models under Settings")),
    stat("AI calls", `${countText(ai.calls)} (${countText(ai.failed)} failed)`),
    stat("Tokens", `${countText(ai.promptTokens)} in · ${countText(ai.completionTokens)} out`)
  );
}

// Says what the net leaves out, so a small number is not read as all that Grubbling did.
function netNote(notCounted) {
  const note = "Goals saved plus the timing of adjusted devices, minus the AI cost.";
  if (notCounted === 0) {
    return note;
  }

  const devices = notCounted === 1 ? "1 adjustment is" : `${notCounted} adjustments are`;
  return `${note} ${devices} not counted, see below.`;
}

// A figure that starts with a digit or a minus sign is big. A sentence, such as why it is unknown, stays in text size.
function stat(label, value, note) {
  const block = element("div", "economy-stat");
  block.append(element("span", "muted", label), element("strong", /^-?\d/.test(value) ? "economy-value" : "economy-value economy-value-words", value));
  if (note) {
    block.append(element("span", "muted", note));
  }

  return block;
}
