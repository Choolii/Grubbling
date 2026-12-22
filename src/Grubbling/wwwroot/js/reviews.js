import { getJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { grubNode } from "./grub.js";
import { dayLabel, reviewMark } from "./review-rows.js";

// The Reviews part of History: the stored daily reviews, newest first, then the week summaries.
const REVIEW_DAYS = 14;

export async function showReviews() {
  const body = document.getElementById("reviews-body");
  document.getElementById("reviews-mark").replaceChildren(grubNode("review", "awake", 40));
  try {
    const reviews = await getJson(`api/reviews?days=${REVIEW_DAYS}`);
    body.replaceChildren(...reviewNodes(reviews));
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

function reviewNodes(reviews) {
  if (reviews.days.length === 0 && reviews.weeks.length === 0) {
    return [element("p", "muted", "The first review is made after 01:00 tomorrow.")];
  }

  const nodes = [grid(reviews.days.map(dayNode))];
  if (reviews.weeks.length > 0) {
    nodes.push(element("h3", "section-label", "Weeks"), grid(reviews.weeks.map(weekNode)));
  }

  return nodes;
}

function grid(blocks) {
  const node = element("div", "review-grid");
  node.append(...blocks);
  return node;
}

// A day: its name and chip, the score line made by code, and the AI's note under it when there is one.
function dayNode(review) {
  return reviewBlock(dayLabel(review.day), review.score, review.aiNote, reviewMark(review));
}

// A week: the goals and rules counted over its days, and the AI notes of the week when there are any.
function weekNode(week) {
  const score = `${week.goalsMet} of ${week.goalsTotal} goals met · ${week.rulesFollowed} of ${week.rulesTotal} rules followed`;
  return reviewBlock(`Week of ${dayLabel(week.weekStart)}`, score, week.notes);
}

function reviewBlock(title, score, note, mark) {
  const block = element("article", "review");
  const head = element("div", "review-head");
  head.append(element("h4", "review-title", title));
  if (mark) {
    head.append(mark);
  }

  block.append(head, element("p", "review-score", score));
  if (note) {
    block.append(element("p", "review-note", note));
  }

  return block;
}
