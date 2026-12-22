// "How it's doing" on an agent's profile: what its newest look back said, and a button that starts one now. The agent
// looks back by itself once a week, at night, once it has run a few times.
import { element, problemFrom } from "./dom.js";
import { reviewAgent } from "./agent-api.js";
import { runWhen } from "./agent-text.js";

// The trigger the server gives a look back (SelfReview.Trigger).
const REVIEW_TRIGGER = "Weekly look back";
const WAITING_NOTE = "The agent is reading its runs. This can take up to two minutes.";

export function reviewCard(agent, runs) {
  const card = element("section", "card");
  const header = element("div", "card-header");
  header.append(element("h2", "card-title", "How it's doing"));

  const body = element("div", "card-body");
  const feedback = element("div", "card-feedback");
  body.append(...reviewNodes(agent.id, runs), reviewButton(agent.id, feedback), feedback);
  card.append(header, body);
  return card;
}

// runs come newest first, so the first look back is the newest. One that failed is skipped, as the server skips it.
function reviewNodes(agentId, runs) {
  const review = runs.find(run => run.trigger === REVIEW_TRIGGER && run.status !== "failed");
  if (!review) {
    return [element("p", "muted", "No look back yet. Once a week, at night, the agent reads its runs from the week, judges them and tidies its notes.")];
  }

  const link = element("a", "agent-link", "See the run");
  link.href = `#agents/${encodeURIComponent(agentId)}/runs/${encodeURIComponent(review.id)}`;
  const when = element("p", "detail-line", `${runWhen(new Date(review.startedUtc), new Date())} · `);
  when.append(link);

  const said = review.summary || "The look back wrote nothing.";
  return [element("p", "agent-summary", said), when];
}

// The button is off while the look back runs, so a second press cannot start another.
function reviewButton(agentId, feedback) {
  const button = element("button", "button", "Look back now");
  button.type = "button";
  button.addEventListener("click", () => reviewNow(agentId, button, feedback));
  return button;
}

async function reviewNow(agentId, button, feedback) {
  feedback.replaceChildren(element("p", "muted", WAITING_NOTE));
  button.disabled = true;
  try {
    const run = await reviewAgent(agentId);
    location.hash = `#agents/${encodeURIComponent(agentId)}/runs/${encodeURIComponent(run.id)}`;
  } catch (error) {
    feedback.replaceChildren(busyOrProblem(error));
    button.disabled = false;
  }
}

function busyOrProblem(error) {
  if (error.status === 409) {
    return element("p", "notice notice-error", "This agent is already running.");
  }

  return problemFrom(error);
}
