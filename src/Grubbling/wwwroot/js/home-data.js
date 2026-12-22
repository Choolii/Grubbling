// Reads what the plan card, the headline and the goals need. Each call may fail on its own, and then only the part that
// needs it says so.
import { getJson } from "./api.js";
import { loadDayPlan } from "./day-plan.js";
import { nameOf } from "./devices.js";
import { newestCheck } from "./goal-checks.js";
import { planItems } from "./plan-items.js";
import { readPeriods } from "./plan-marks.js";
import { mergeSlots, readSlots } from "./price-math.js";

// { value } when the call answered, else { error }.
function attempt(promise) {
  return promise.then(value => ({ value }), error => {
    console.error(error);
    return { error };
  });
}

// An older server has no forecast, so a failure only means there is none.
async function loadForecast() {
  try {
    return await getJson("api/prices/forecast");
  } catch (error) {
    console.info("No price forecast.", error);
    return { slots: [] };
  }
}

// The goals' plans with the newest check of each. One goal's check failing leaves that goal without a check line.
export async function loadGoals() {
  const plans = await getJson("api/goals/plans");
  const checks = new Map();
  await Promise.all(plans.map(async plan => {
    const { value } = await attempt(newestCheck(plan.instructionId));
    if (value) {
      checks.set(plan.instructionId, value);
    }
  }));
  return { plans, checks };
}

export async function loadPlanData(status, goalsPromise) {
  const [prices, actions, dayPlan, forecast, goals, instructions, daysAhead] = await Promise.all([
    attempt(getJson("api/prices")),
    attempt(getJson("api/plan")),
    attempt(loadDayPlan()),
    loadForecast(),
    attempt(goalsPromise),
    attempt(getJson("api/instructions")),
    attempt(getJson("api/days-ahead"))
  ]);

  const nowMs = Date.now();
  const published = readSlots(prices.value?.slots ?? []);
  const plan = dayPlan.value ?? null;

  return {
    nowMs,
    nameOf,
    unit: prices.value?.unit ?? null,
    priceError: prices.error,
    noPrices: noPricesText(status),
    slots: published.length === 0 ? [] : mergeSlots(published, readSlots(forecast?.slots ?? [], true)),
    actionsError: actions.error,
    dayPlan: plan,
    periods: readPeriods(plan?.periods ?? []),
    looks: daysAhead.value?.days ?? [],
    checks: goals.value?.checks ?? new Map(),
    items: planItems({
      actions: actions.value ?? [],
      steps: plan?.steps ?? [],
      goals: goals.value?.plans ?? [],
      instructions: instructions.value ?? [],
      nameOf,
      nowMs
    })
  };
}

// A missing sensor is the usual reason. Otherwise the sensor is set, and its prices are not out yet (tomorrow's come around 13:15).
function noPricesText(status) {
  if (status && !status.priceSensor) {
    return "No price sensor is set.";
  }

  return "No prices yet.";
}
