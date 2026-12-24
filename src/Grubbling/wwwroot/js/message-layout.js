// The fixed parts of a chat: the header, the log, the box for a new message, and the bar that stands in for the box while
// an earlier chat is read. The header and the log are drawn again on each change. The rest stays as it is.
import { button, element } from "./dom.js";
import { iconButton } from "./icons.js";
import { buildComposer } from "./message-composer.js";

// The actions are what the thread does: send, stop, jump and showCurrent.
export function buildPane(actions) {
  const pane = element("div", "thread");
  const header = element("div", "thread-header");
  const loadNotice = element("div", "thread-notice");
  const log = element("div", "thread-log");
  const sendNotice = element("div", "thread-notice");

  // Shown while the user has scrolled up, over the end of the log.
  const jump = iconButton("down", "Go to the newest message", "round-button thread-jump", actions.jump);
  jump.hidden = true;
  const jumpPlace = element("div", "thread-jump-place");
  jumpPlace.append(jump);

  const readBar = element("div", "thread-read-bar");
  readBar.append(button("Back to the current chat", actions.showCurrent));
  readBar.hidden = true;

  const { composer, input, stop, send } = buildComposer(actions);
  pane.append(header, loadNotice, log, jumpPlace, sendNotice, composer, readBar);
  return { pane, header, loadNotice, log, jump, sendNotice, composer, readBar, input, stop, send };
}
