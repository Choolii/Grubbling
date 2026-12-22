import { showAboutSettings } from "./settings-about.js";
import { initAiSettings, showAiSettings } from "./settings-ai.js";
import { showDeviceSettings } from "./device-settings.js";
import { showInventorySettings } from "./settings-inventory.js";
import { showPriceSettings } from "./price-settings.js";
import { showSettingsIndex } from "./settings-index.js";
import { showMcpSettings } from "./settings-mcp.js";
import { showHandbooks } from "./handbooks.js";

// Each Settings page is a section of the page, and only the chosen one is shown.
// A page's show receives the rest of the hash. The Devices page uses it to name the device to focus.
const PAGES = [
  { key: "price", show: showPriceSettings },
  { key: "devices", show: showDeviceSettings },
  { key: "handbooks", show: showHandbooks },
  { key: "inventory", show: showInventorySettings },
  { key: "mcp", show: showMcpSettings },
  { key: "ai", show: showAiSettings },
  { key: "about", show: showAboutSettings }
];

export function initSettings() {
  initAiSettings();
}

// An unknown page name shows the index, so no hash leads to an empty page.
export function showSettings(sub, rest) {
  const page = PAGES.find(candidate => candidate.key === sub);
  document.getElementById("settings-index").hidden = page !== undefined;
  for (const candidate of PAGES) {
    document.getElementById(`settings-${candidate.key}`).hidden = candidate !== page;
  }

  if (page) {
    page.show(rest);
  } else {
    showSettingsIndex();
  }
}
