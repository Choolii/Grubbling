// The buttons under the chat when the agent has asked a question with choices. The answer is sent as an ordinary message,
// so the user can always write something else instead.
import { button, element } from "./dom.js";

// The questions with choices that the user has not answered yet: those after the user's last message.
export function openChoices(messages) {
  const lastFromUser = messages.findLastIndex(message => message.from === "user");
  return messages.slice(lastFromUser + 1).filter(message => message.isQuestion && message.choices.length > 0);
}

// The message for the picked choices, one list for each question. With more than one question, each answer says which
// question it belongs to.
export function answerText(questions, picked) {
  if (questions.length === 1) {
    return picked[0].join(", ");
  }

  return questions.map((question, index) => `${question.text}\n${picked[index].join(", ")}`).join("\n\n");
}

// Null when there is nothing to pick. Send takes the message, and answers true when it was sent.
export function choicesNode(messages, send) {
  const questions = openChoices(messages);
  if (questions.length === 0) {
    return null;
  }

  const picked = questions.map(() => []);
  // One plain question is answered by one press. Otherwise the user picks first and then presses Answer.
  const answersAtOnce = questions.length === 1 && !questions[0].pickSeveral;
  const node = element("div", "choices");
  const answer = button("Answer", () => sendPicked(node, questions, picked, send));
  answer.classList.add("button-filled");
  answer.disabled = true;

  questions.forEach((question, index) => {
    if (questions.length > 1) {
      node.append(element("div", "choices-question", question.text));
    }

    node.append(choiceRow(question, choice => {
      picked[index] = nextPicked(picked[index], choice, question.pickSeveral);
      answer.disabled = picked.some(list => list.length === 0);
      if (answersAtOnce) {
        sendPicked(node, questions, picked, send);
      }

      return picked[index];
    }));
  });

  if (!answersAtOnce) {
    node.append(answer);
  }

  node.append(element("div", "choices-hint", "Or write your own answer below."));
  return node;
}

// A press picks a choice, and a second press takes it back when several can be picked.
export function nextPicked(picked, choice, several) {
  if (!several) {
    return [choice];
  }

  return picked.includes(choice) ? picked.filter(item => item !== choice) : [...picked, choice];
}

function choiceRow(question, pick) {
  const row = element("div", "choices-row");
  row.setAttribute("role", "group");
  row.setAttribute("aria-label", question.text);

  const buttons = question.choices.map(choice => button(choice, () => {
    const now = pick(choice);
    buttons.forEach(item => item.setAttribute("aria-pressed", String(now.includes(item.textContent))));
  }));
  buttons.forEach(item => item.setAttribute("aria-pressed", "false"));
  row.append(...buttons);
  return row;
}

// The buttons go off while the answer is sent, and on again if it could not be sent.
async function sendPicked(node, questions, picked, send) {
  const buttons = [...node.querySelectorAll("button")];
  buttons.forEach(item => { item.disabled = true; });
  const sent = await send(answerText(questions, picked));
  if (!sent) {
    buttons.forEach(item => { item.disabled = false; });
  }
}
