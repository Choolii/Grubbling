import { getJson } from "./api.js";
import { element, problemFrom, row, stackedRow } from "./dom.js";
import { offerSuggestion } from "./draft-handoff.js";
import { swap } from "./keep-focus.js";
import { dayLabel, reviewMark } from "./review-rows.js";

// The Yesterday card on the Home tab: the score and the AI's note for yesterday, each suggestion with a button, and on
// request the last week. The card fills again every 30 seconds, so the week stays open once it was opened.
let showingWeek = false;

export async function fillYesterday(body) {
  const review = await latestOrNull();
  if (review === null) {
    swap(body, [element("p", "muted", "The first review is made after 01:00 tomorrow.")]);
    return;
  }

  const lines = [...reviewLines(review), weekButton(body)];
  if (showingWeek) {
    lines.push(await weekList());
  }

  swap(body, lines);
}

// A review that is not made yet answers 404. That is an answer, not a failure, so it gives null.
async function latestOrNull() {
  try {
    return await getJson("api/reviews/latest");
  } catch (error) {
    if (error.status === 404) {
      return null;
    }

    throw error;
  }
}

function reviewLines(review) {
  const lines = [element("p", "review-score", review.score)];
  if (review.aiNote) {
    lines.push(element("p", "muted", review.aiNote));
  }

  for (const suggestion of review.aiSuggestions) {
    lines.push(suggestionRow(suggestion));
  }

  return lines;
}

// The suggestion goes to the Instructions tab, where its box is filled. Nothing is sent from here.
function suggestionRow(suggestion) {
  const button = element("button", "button", "Draft this change");
  button.type = "button";
  button.addEventListener("click", () => offerSuggestion(suggestion));
  return stackedRow(suggestion.text, null, button);
}

function weekButton(body) {
  const button = element("button", "button", showingWeek ? "Hide the week" : "Show the week");
  button.type = "button";
  button.addEventListener("click", () => {
    showingWeek = !showingWeek;
    fillYesterday(body).catch(error => body.replaceChildren(problemFrom(error)));
  });

  return button;
}

// The last seven days, newest first, each with its score line and a chip.
async function weekList() {
  const reviews = await getJson("api/reviews?days=7");
  if (reviews.days.length === 0) {
    return element("p", "muted", "No reviews in the last 7 days yet.");
  }

  const list = element("div", "week-list");
  list.append(...reviews.days.map(weekRow));
  return list;
}

function weekRow(review) {
  return row(dayLabel(review.day), review.score, reviewMark(review));
}
