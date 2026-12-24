import assert from "node:assert/strict";
import { test } from "node:test";
import { visibleChat } from "../../src/Grubbling/wwwroot/js/conversation.js";
import { stepsTitle } from "../../src/Grubbling/wwwroot/js/step-words.js";

const at = hour => `2026-01-01T0${hour}:00:00Z`;
const data = {
  messages: [
    { from: "user", text: "old", timeUtc: at(1) },
    { from: "mark", text: "New conversation", timeUtc: at(3) },
    { from: "user", text: "new", timeUtc: at(4) }
  ],
  suggestions: [{ id: "s1", status: "open", createdUtc: at(2) }, { id: "s2", status: "used", createdUtc: at(2) }],
  changes: [
    { id: "c1", status: "pending", createdUtc: at(2) },
    { id: "c2", status: "approved", outcome: "Done.", createdUtc: at(2) },
    { id: "c3", status: "approved", outcome: null, createdUtc: at(2) },
    { id: "c4", status: "rejected", createdUtc: at(5) }
  ]
};

test("only the new conversation is shown, with the cards that still wait", () => {
  const chat = visibleChat(data, false);
  assert.deepEqual(chat.messages.map(message => message.text), ["new"]);
  assert.deepEqual(chat.suggestions.map(card => card.id), ["s1"]);
  assert.deepEqual(chat.changes.map(card => card.id), ["c1", "c3", "c4"]);
  assert.equal(chat.hasEarlier, true);
  assert.equal(chat.isNew, false);
});

test("everything is shown when the user asks for the earlier messages", () => {
  const chat = visibleChat(data, true);
  assert.equal(chat.messages.length, 3);
  assert.equal(chat.changes.length, 4);
  assert.equal(chat.hasEarlier, false);
});

test("a conversation without messages is new", () => {
  assert.equal(visibleChat({ ...data, messages: data.messages.slice(0, 2) }, false).isNew, true);
  assert.equal(visibleChat({ ...data, messages: [] }, false).isNew, true);
});

test("the steps say how many did not work", () => {
  assert.equal(stepsTitle([{ failed: false }]), "1 step");
  assert.equal(stepsTitle([{ failed: true }, { failed: false }]), "2 steps, 1 did not work");
});
