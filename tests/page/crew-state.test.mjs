import assert from "node:assert/strict";
import { test } from "node:test";
import { agentState, builtInState, isAsking } from "../../src/Grubbling/wwwroot/js/crew-state.js";

const view = (fields = {}, status = "active") => ({ agent: { id: "a b", name: "Heat model", status, events: [] }, ...fields });
const when = utc => utc;

test("waiting for the user comes first, then paused, then a failed run", () => {
  assert.equal(agentState(view({}, "paused"), true, when).mood, "ask");
  assert.deepEqual(agentState(view({ lastRunStatus: "failed" }, "paused"), false, when), { mood: "sleep", line: "Paused" });
  assert.equal(agentState(view({ lastRunStatus: "failed", nextRunUtc: "20:00" }), false, when).line, "Last run failed");
});

test("otherwise the next run, the last result, or how it starts", () => {
  assert.equal(agentState(view({ nextRunUtc: "20:00" }), false, when).line, "Next: 20:00");
  assert.equal(agentState(view({ lastRunSummary: "All calm." }), false, when).line, "All calm.");
  assert.equal(agentState(view(), false, when).line, "Runs when you ask");
});

test("only the day plan thinks, and only while it is planning", () => {
  const entry = job => ({ job, lastRunUtc: null, lastRunText: "Not run yet" });
  assert.equal(builtInState(entry("Plan"), true, when).mood, "think");
  assert.equal(builtInState(entry("Review"), true, when).mood, "awake");
});

test("an agent asks through a request, a suggestion or a question", () => {
  const agent = view().agent;
  const none = { waiting: [], suggestions: [], questions: [] };
  assert.equal(isAsking(agent, none), false);
  assert.equal(isAsking(agent, { ...none, waiting: [{ agentName: "Heat model" }] }), true);
  assert.equal(isAsking(agent, { ...none, suggestions: [{ agentId: "a b" }] }), true);
  assert.equal(isAsking(agent, { ...none, questions: [{ link: "#messages/a%20b" }] }), true);
});
