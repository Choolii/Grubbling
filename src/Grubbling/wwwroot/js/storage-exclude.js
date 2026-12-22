// The entities the user chose to stop saving history for, as the lines for configuration.yaml. Home Assistant has no way
// to change this from outside, so the page writes the lines and the user pastes them in and restarts. Nothing is sent.
import { button, element } from "./dom.js";

// bytesPerRow turns the rows a day into the megabytes the list saves.
export function excludeBox(bytesPerRow) {
  const chosen = new Map();
  const node = element("div", "storage-exclude");
  node.hidden = true;

  const text = element("textarea", "field storage-yaml");
  text.readOnly = true;
  text.rows = 8;

  const copy = button("Copy", async () => {
    text.select();
    try {
      await navigator.clipboard.writeText(text.value);
      copy.textContent = "Copied";
    } catch {
      // The page may not be allowed to write the clipboard. The text is selected, so Ctrl+C copies it.
      copy.textContent = "Press Ctrl+C";
    }
  });

  const clear = button("Clear the list", () => {
    chosen.clear();
    draw();
  });

  const saves = element("p", "storage-saves");
  const actions = element("div", "actions");
  actions.append(copy, clear);
  node.append(
    element("h3", "storage-heading", "Stop saving history"),
    element("p", "muted",
      "Add these lines to configuration.yaml. If it already has recorder: or exclude:, put the entities under the ones you have. " +
      "Then restart Home Assistant. The history already saved stays until it is cleared or grows old."),
    saves,
    text,
    actions);

  function draw() {
    node.hidden = chosen.size === 0;
    const lines = [...chosen.keys()].sort().map(entityId => `      - ${entityId}`);
    const rows = [...chosen.values()].reduce((sum, perDay) => sum + perDay, 0);
    const count = chosen.size === 1 ? "1 entity" : `${chosen.size} entities`;
    saves.textContent = `${count}, about ${rows} rows and ${((rows * bytesPerRow) / 1_000_000).toFixed(1)} MB a day less.`;
    text.value = ["recorder:", "  exclude:", "    entities:", ...lines].join("\n");
    copy.textContent = "Copy";
  }

  return {
    node,
    // items are the storage rows, with their writes a day.
    add(items) {
      items.forEach(item => chosen.set(item.entityId, item.recorderPerDay ?? 0));
      draw();
      node.scrollIntoView({ behavior: "smooth", block: "nearest" });
    }
  };
}
