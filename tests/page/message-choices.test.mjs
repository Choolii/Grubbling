import assert from "node:assert/strict";
import { test } from "node:test";
import { answerText, nextPicked, openChoices } from "../../src/Grubbling/wwwroot/js/message-choices.js";

const question = { from: "agent", isQuestion: true, text: "Which room?", choices: ["Hall", "Bath"] };
const reply = { from: "agent", isQuestion: false, text: "I asked you.", choices: [] };
const answer = { from: "user", isQuestion: false, text: "Hall", choices: [] };

test("a question waits until the user writes, also when the agent wrote after it", () => {
  assert.deepEqual(openChoices([answer, question, reply]), [question]);
  assert.deepEqual(openChoices([question, answer]), []);
  assert.deepEqual(openChoices([{ ...question, choices: [] }]), []);
});

test("the answer names its question only when there is more than one", () => {
  assert.equal(answerText([question], [["Hall", "Bath"]]), "Hall, Bath");
  assert.equal(answerText([question, { ...question, text: "When?" }], [["Hall"], ["Now"]]), "Which room?\nHall\n\nWhen?\nNow");
});

test("a second press takes back a choice when several can be picked", () => {
  assert.deepEqual(nextPicked(["Hall"], "Bath", false), ["Bath"]);
  assert.deepEqual(nextPicked(["Hall"], "Bath", true), ["Hall", "Bath"]);
  assert.deepEqual(nextPicked(["Hall", "Bath"], "Hall", true), ["Bath"]);
});
