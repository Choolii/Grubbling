import { getJson } from "./api.js";
import { problemFrom } from "./dom.js";
import { fillAdjustments } from "./economy-adjustments.js";
import { fillDays } from "./economy-days.js";
import { fillSummary } from "./economy-summary.js";
import { fillGoals, fillUsage } from "./economy-tables.js";

// The Economy tab: what the AI cost and what the goals saved, over the days the user picks. It only reads from the server.
// The parts are the ids in PARTS, and a failed read is shown in each of them.
const PARTS = ["economy-summary", "economy-days", "economy-jobs", "economy-models", "economy-agents", "economy-adjustments", "economy-goals"];

export function initEconomy() {
  document.getElementById("economy-period").addEventListener("change", showEconomy);
}

export async function showEconomy() {
  const days = document.getElementById("economy-period").value;
  try {
    const economy = await getJson(`api/economy?days=${days}`);
    fillEconomy(economy);
  } catch (error) {
    showProblem(error);
  }
}

function fillEconomy(economy) {
  const { currency } = economy;
  fillSummary(economy);
  fillDays(economy.ai.perDay, currency);
  fillUsage("economy-jobs", economy.ai.perUse, currency);
  fillUsage("economy-models", economy.ai.perModel, currency);
  fillUsage("economy-agents", economy.ai.perAgent, currency, "No agent called the AI in this period yet.");
  fillAdjustments(economy.adjustments, currency);
  fillGoals(economy.goals, currency);
}

// problemFrom logs the error once. The same message goes into each part, so no part shows old figures.
function showProblem(error) {
  const problem = problemFrom(error);
  for (const id of PARTS) {
    document.getElementById(id).replaceChildren(problem.cloneNode(true));
  }
}
