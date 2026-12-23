import assert from "node:assert/strict";
import { test } from "node:test";
import { changeWords, isRunning } from "../../src/Grubbling/wwwroot/js/message-change.js";

test("an approved change shows its outcome, and says so while it runs", () => {
  assert.equal(changeWords({ status: "approved", outcome: "Done." }), "Done.");
  assert.equal(changeWords({ status: "approved", outcome: null }), "Approved. Working on it…");
  assert.equal(isRunning({ status: "approved", outcome: null }), true);
  assert.equal(isRunning({ status: "pending", outcome: null }), false);
});

test("a change that was not approved says that nothing was done", () => {
  assert.match(changeWords({ status: "rejected" }), /Nothing was done/);
  assert.match(changeWords({ status: "expired" }), /Nothing was done/);
});
