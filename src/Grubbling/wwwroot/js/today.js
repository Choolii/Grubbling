// The Home tab: the headline, the crew, what needs attention, the plan and the cards under it. It fills itself again every
// 30 seconds, and each part only changes what really changed, so the user's place is kept.
import { problemFrom } from "./dom.js";
import { loadDeviceNames } from "./devices.js";
import { fillYesterday } from "./yesterday.js";
import { fillDaysAhead } from "./days-ahead.js";
import { fillGoals } from "./goals-card.js";
import { showInventoryCard } from "./inventory-card.js";
import { showSuggestionsCard } from "./agent-suggestions.js";
import { showAttentionCard } from "./attention.js";
import { setPlanning, showCrew } from "./crew.js";
import { drawHeadline, wireWishForm } from "./hero.js";
import { loadGoals, loadPlanData } from "./home-data.js";
import { loadStatus } from "./home-status.js";
import { showPlanAgain } from "./plan-again.js";
import { drawPlan } from "./plan-card.js";

// True while a refresh is running. A refresh that starts meanwhile is skipped, because the running one fills the cards.
let refreshing = false;

// Called when the Home tab is shown, and every 30 seconds while it is on screen.
// The status comes first, because the times on every card depend on the home's time zone.
export async function showHome() {
  wireWishForm();
  if (refreshing) {
    return;
  }

  refreshing = true;
  try {
    const status = await loadStatus(showHome);
    await loadDeviceNames();

    // These parts decide for themselves whether to show, and report their own failures, so they are not awaited.
    showInventoryCard();
    showSuggestionsCard();
    showAttentionCard();
    showCrew();

    const goals = loadGoals();
    await Promise.all([
      showPlan(status, goals),
      fillCard("days-ahead-body", fillDaysAhead),
      fillCard("yesterday-body", fillYesterday),
      fillCard("goals-body", body => fillGoals(body, goals))
    ]);
  } finally {
    refreshing = false;
  }
}

// Also used by "Plan again now", so a Home refresh that is already running cannot hold the new plan up.
async function showPlan(status, goals) {
  const data = await loadPlanData(status, goals);
  drawPlan(data);
  // When the plan cannot be read, the headline must not claim that nothing is planned.
  drawHeadline(data.dayPlan, data.items.length > 0 || Boolean(data.actionsError), data.nowMs);

  // There is nothing to plan from without prices, so the button waits for them.
  const slot = document.getElementById("plan-again-slot");
  slot.hidden = data.slots.length === 0;
  showPlanAgain(slot, {
    onDone: () => showPlan(status, loadGoals()),
    onBusy: setPlanning
  });
}

// Each card loads its own data. A failure shows inside that card, and the other cards still fill in.
function fillCard(bodyId, fill) {
  const body = document.getElementById(bodyId);
  return fill(body).catch(error => body.replaceChildren(problemFrom(error)));
}
