// The "What it may see" part of the agent form. With the whole home ticked, the areas and devices are not asked for. Without
// it, the areas are ticked one by one, and the devices are typed in, one id a line.
import { element } from "./dom.js";
import { checkBox } from "./agent-view.js";

// The areas are named as Home Assistant has them, since that is what the agent's scope matches. An area the agent already
// has is listed too, even when the home no longer has it, so saving the form does not drop it without the user seeing.
export function scopeEditor(scope, areaNames) {
  const whole = checkBox("Whole home", scope.wholeHome);
  const names = [...new Set([...areaNames, ...scope.areas])];
  const areas = names.map(name => ({ name, check: checkBox(name, scope.areas.includes(name)) }));
  const entities = entityBox(scope.entityIds);

  const detail = element("div");
  detail.append(areasBlock(areas), entitiesBlock(entities));
  detail.hidden = whole.box.checked;
  whole.box.addEventListener("change", () => {
    detail.hidden = whole.box.checked;
  });

  const node = element("div");
  node.append(whole.label, detail);

  return {
    node,
    read: () => ({
      wholeHome: whole.box.checked,
      areas: areas.filter(area => area.check.box.checked).map(area => area.name),
      entityIds: entityIds(entities)
    })
  };
}

function areasBlock(areas) {
  const block = element("div", "scope-block");
  block.append(element("p", "form-label", "Areas"));
  if (areas.length === 0) {
    block.append(element("p", "form-help", "Home Assistant has no areas with devices. Type the device ids below."));
    return block;
  }

  block.append(...areas.map(area => area.check.label));
  return block;
}

function entitiesBlock(entities) {
  const block = element("div", "scope-block");
  block.append(element("p", "form-label", "Devices"), entities);
  block.append(element("p", "form-help", "One entity id a line, such as sensor.bastustuga_temperature."));
  return block;
}

function entityBox(entityIds) {
  const box = element("textarea", "field");
  box.rows = 4;
  box.value = entityIds.join("\n");
  return box;
}

// Blank lines and spaces are dropped, so a pasted list is read as it looks.
function entityIds(box) {
  return box.value
    .split(/\r?\n/)
    .map(line => line.trim())
    .filter(line => line !== "");
}
