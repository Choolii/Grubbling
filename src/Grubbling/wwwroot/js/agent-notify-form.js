// The "Send notifications to" part of the agent form: a tick box for each notify service Home Assistant has. It is shown only
// while the notify tool is ticked, because a notification needs someone to send it to.
import { element } from "./dom.js";
import { checkBox, fieldBlock } from "./agent-view.js";

const NOTIFY_TOOL = "notify";

// targets are the agent's saved notify services. A saved one that Home Assistant no longer lists is still shown, so saving
// the form does not drop it without the user seeing that.
export function notifyEditor(targets, services) {
  const names = [...new Set([...services, ...targets])].sort();
  const boxes = names.map(name => ({ name, check: checkBox(name, targets.includes(name)) }));

  const list = element("div");
  if (names.length === 0) {
    list.append(element("p", "muted", "No notify services could be read from Home Assistant."));
  }

  for (const box of boxes) {
    list.append(box.check.label);
  }

  const node = fieldBlock("Send notifications to", "Up to five. Only the services Home Assistant has are listed.", list);
  node.hidden = true;

  return {
    node,
    showFor: toolNames => {
      node.hidden = !toolNames.includes(NOTIFY_TOOL);
    },
    read: () => boxes.filter(box => box.check.box.checked).map(box => box.name)
  };
}
