// What the Yesterday card and the Reviews list share: a day's name, and the mark that says whether the day went well.
import { chip } from "./dom.js";

// The date is written in UTC, so the home's zone can never move a day to the day before or after.
const dayFormat = new Intl.DateTimeFormat(undefined, { weekday: "short", day: "numeric", month: "short", timeZone: "UTC" });

// "Mon 9 Nov", from a day as text, "2026-11-09".
export function dayLabel(day) {
  return dayFormat.format(new Date(`${day}T00:00:00Z`));
}

// A tick when the day went well, a cross when it did not.
export function reviewMark(review) {
  const wentWell = dayWentWell(review);
  const mark = chip(wentWell ? "✓" : "✗", wentWell ? "success" : "error");

  // A screen reader would only say "check mark", so the chip says what it means.
  mark.title = wentWell ? "Went as planned" : "Something was missed";
  mark.setAttribute("role", "img");
  mark.setAttribute("aria-label", mark.title);
  return mark;
}

// A day went well when every goal was met and no rule was missed, the same way the score counts them.
function dayWentWell(review) {
  return review.goals.every(goal => goal.met) && review.rules.every(rule => !ruleMissed(rule));
}

function ruleMissed(rule) {
  return rule.missed || rule.actions.some(action => action.followed === false);
}
