// The buttons on an agent's profile: Run now, Edit, Pause or Resume, and Delete. A failure shows under them, and the
// profile keeps what it showed.
import { element, problemFrom } from "./dom.js";
import { deleteAgent, pauseAgent, resumeAgent, runAgent } from "./agent-api.js";

const ACTIVE = "active";
const RUNNING_NOTE = "The agent is looking. This can take up to two minutes.";

// redraw draws the profile again, so it shows what was saved.
export function controlsNode(agent, redraw) {
  const feedback = element("div", "card-feedback");
  const row = element("div", "actions");
  row.append(
    runButton(agent, feedback),
    editButton(agent),
    statusButton(agent, feedback, redraw),
    deleteButton(agent, feedback)
  );

  const node = element("div", "profile-controls");
  node.append(row, feedback);
  return node;
}

function actionButton(label, className, onClick) {
  const button = element("button", className, label);
  button.type = "button";
  button.addEventListener("click", onClick);
  return button;
}

async function attempt(feedback, change) {
  feedback.replaceChildren();
  try {
    await change();
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
  }
}

// The edit form is an Agents page, so the button goes there. Save and Cancel come back to the profile.
function editButton(agent) {
  return actionButton("Edit", "button", () => {
    location.hash = `#agents/${encodeURIComponent(agent.id)}/edit`;
  });
}

function statusButton(agent, feedback, redraw) {
  const pausing = agent.status === ACTIVE;
  return actionButton(pausing ? "Pause" : "Resume", "button", () => attempt(feedback, async () => {
    if (pausing) {
      await pauseAgent(agent.id);
    } else {
      await resumeAgent(agent.id);
    }

    await redraw();
  }));
}

// Delete takes the agent's runs and chat with it, so the user is asked first.
function deleteButton(agent, feedback) {
  return actionButton("Delete", "button button-danger", () => {
    if (!window.confirm("Delete this agent? Its runs are deleted with it.")) {
      return;
    }

    attempt(feedback, async () => {
      await deleteAgent(agent.id);
      location.hash = "#messages";
    });
  });
}

// The button is off while the run waits, so a second press cannot start another run of the same agent.
function runButton(agent, feedback) {
  return actionButton("Run now", "button button-filled", event => runNow(agent.id, event.currentTarget, feedback));
}

async function runNow(id, button, feedback) {
  feedback.replaceChildren(element("p", "muted", RUNNING_NOTE));
  setRunning(button, true);
  try {
    const run = await runAgent(id);
    location.hash = `#agents/${encodeURIComponent(id)}/runs/${encodeURIComponent(run.id)}`;
  } catch (error) {
    feedback.replaceChildren(runProblem(error));
    setRunning(button, false);
  }
}

// The server answers 409 when the agent is already running. That is said in plain words, not as a code.
function runProblem(error) {
  if (error.status === 409) {
    return element("p", "notice notice-error", "This agent is already running.");
  }

  return problemFrom(error);
}

function setRunning(button, running) {
  button.disabled = running;
  button.textContent = running ? "Running…" : "Run now";
}
