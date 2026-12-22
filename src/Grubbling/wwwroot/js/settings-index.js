import { element } from "./dom.js";
import { devicesStatus } from "./device-settings.js";
import { inventoryStatus } from "./settings-inventory.js";
import { priceStatus } from "./price-settings.js";
import { aiStatus } from "./settings-ai.js";
import { aboutStatus } from "./settings-about.js";
import { mcpStatus } from "./settings-mcp.js";
import { handbooksStatus } from "./handbooks.js";

// The index of Settings: one row for each page, with a one-line status. Each status is read on its own, so a failure
// shows in its row and the other rows still fill in.
const PAGES = [
  { key: "price", title: "Electricity price", status: priceStatus },
  { key: "devices", title: "Devices", status: devicesStatus },
  { key: "handbooks", title: "Handbooks", status: handbooksStatus },
  { key: "inventory", title: "Get to know the home", status: inventoryStatus },
  { key: "ai", title: "AI", status: aiStatus },
  { key: "mcp", title: "MCP access", status: mcpStatus },
  { key: "about", title: "About and safety", status: aboutStatus }
];

export function showSettingsIndex() {
  document.getElementById("settings-list").replaceChildren(...PAGES.map(indexRow));
}

function indexRow(page) {
  const link = element("a", "settings-row");
  link.href = `#settings/${page.key}`;

  const status = element("span", "settings-status", "Loading…");
  const main = element("span", "settings-row-main");
  main.append(element("span", "settings-title", page.title), status);

  link.append(main, decorative(element("span", "settings-chevron", "›")));
  fillStatus(page, status);
  return link;
}

// The chevron is for looks. The title says what the row is, so a screen reader skips it.
function decorative(node) {
  node.setAttribute("aria-hidden", "true");
  return node;
}

// A failed read is logged and shown in the row. The other rows are not affected.
async function fillStatus(page, status) {
  try {
    status.textContent = await page.status();
  } catch (error) {
    console.error(error);
    status.textContent = "Could not read";
  }
}
