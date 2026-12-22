// The "Tools" part of the agent form: the tools the server lists, in three groups. A tool is ticked to let the agent use it.
import { element } from "./dom.js";
import { checkBox } from "./agent-view.js";
import { toolLabel } from "./agent-text.js";

// The groups in the order they show. The levels are what the server calls the tool's reach. The say and suggest tools
// share one group, since both let the agent speak to the user without changing the home. The act tools have their own group,
// and none of them is ticked for a new agent.
const GROUPS = [
  { levels: ["read"], title: "Read" },
  { levels: ["note"], title: "Write a note" },
  { levels: ["say", "suggest"], title: "Say and suggest" },
  { levels: ["act"], title: "Act" }
];

// Each tool is a tick box with its description under it. The read gives the names of the ticked tools. onChange is told the
// names again whenever a box changes, so a part of the form that depends on a tool can show or hide itself.
export function toolsEditor(tools, chosen, onChange = () => {}) {
  const boxes = tools.map(tool => ({
    name: tool.name,
    level: tool.level,
    description: tool.description,
    check: checkBox(toolLabel(tool.name), chosen.includes(tool.name))
  }));

  const read = () => boxes.filter(box => box.check.box.checked).map(box => box.name);
  for (const box of boxes) {
    box.check.box.addEventListener("change", () => onChange(read()));
  }

  const node = element("div");
  for (const group of GROUPS) {
    node.append(groupBlock(group, boxes.filter(box => group.levels.includes(box.level))));
  }

  return { node, read };
}

function groupBlock(group, boxes) {
  const block = element("div", "tool-group");
  block.append(element("p", "section-label", group.title));
  for (const box of boxes) {
    block.append(toolOption(box));
  }

  return block;
}

function toolOption(box) {
  const option = element("div", "tool-option");
  option.append(box.check.label, element("p", "form-help", box.description));
  return option;
}
