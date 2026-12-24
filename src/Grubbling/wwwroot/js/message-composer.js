// The box for a new message: a text that grows as the user writes, with the round buttons to send and to stop in it.
import { element } from "./dom.js";
import { iconButton } from "./icons.js";

const MAX_LENGTH = 2000;
// The count shows only when the text is close to the limit.
const COUNT_FROM = 1800;

// The actions are what the thread does: send and stop.
export function buildComposer(actions) {
  const input = element("textarea", "composer-text");
  input.rows = 1;
  input.maxLength = MAX_LENGTH;
  input.placeholder = "Write a message";
  input.setAttribute("aria-label", "Message");

  const counter = element("span", "composer-count");
  const stop = iconButton("stop", "Stop", "round-button", actions.stop);
  const send = iconButton("send", "Send", "round-button", actions.send);
  stop.hidden = true;
  send.disabled = true;

  const bottom = element("div", "composer-bottom");
  bottom.append(counter, stop, send);

  const box = element("div", "composer");
  box.append(input, bottom);
  // The whole box looks like one field, so a press anywhere in it starts writing.
  box.addEventListener("click", event => {
    if (event.target === box || event.target === bottom) {
      input.focus();
    }
  });

  input.addEventListener("input", () => {
    fitHeight(input);
    counter.textContent = countWords(input.value.length);
  });

  const composer = element("div", "thread-composer");
  composer.append(box);
  return { composer, input, stop, send };
}

// Empty until the text is close to the limit.
export function countWords(length) {
  return length < COUNT_FROM ? "" : `${length}/${MAX_LENGTH}`;
}

// As high as the text. The style sheet has the most it may be, and then the text scrolls.
function fitHeight(input) {
  input.style.height = "auto";
  input.style.height = `${input.scrollHeight}px`;
}
