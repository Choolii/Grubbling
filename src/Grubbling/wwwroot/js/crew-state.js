// What each member of the crew is doing, from what the API says. Pure, so it can be tested. Nothing is shown as running
// unless it is: the only run the page can know about is the plan it asked for itself.

// The mood and the line under an agent's name. asks says that the agent waits for the user.
export function agentState(view, asks, nextText) {
  if (asks) {
    return { mood: "ask", line: "Waiting for your answer" };
  }

  if (view.agent.status === "paused") {
    return { mood: "sleep", line: "Paused" };
  }

  if (view.lastRunStatus === "failed") {
    return { mood: "awake", line: "Last run failed" };
  }

  if (view.nextRunUtc) {
    return { mood: "awake", line: `Next: ${nextText(view.nextRunUtc)}` };
  }

  if (view.lastRunSummary) {
    return { mood: "awake", line: view.lastRunSummary };
  }

  return { mood: "awake", line: view.agent.events?.length ? "Runs when something happens" : "Runs when you ask" };
}

export function builtInState(entry, planning, whenText) {
  if (planning && entry.job === "Plan") {
    return { mood: "think", line: "Planning…" };
  }

  if (!entry.lastRunUtc) {
    return { mood: "awake", line: entry.lastRunText };
  }

  return { mood: "awake", line: `${whenText(entry.lastRunUtc)}: ${entry.lastRunText}` };
}

// An agent waits for the user when it has a request to approve, an open suggestion, or a question in its chat.
export function isAsking(agent, { waiting, suggestions, questions }) {
  return waiting.some(action => action.agentName === agent.name)
    || suggestions.some(suggestion => suggestion.agentId === agent.id)
    || questions.some(question => question.link === `#messages/${encodeURIComponent(agent.id)}`);
}
