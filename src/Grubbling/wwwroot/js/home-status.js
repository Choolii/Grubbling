// The line at the top of Home: the home's time zone is read with it, and each missing piece gets a chip.
import { getJson } from "./api.js";
import { button, chip, element, problemFrom } from "./dom.js";
import { dismissNotice } from "./prices.js";
import { setHomeZone } from "./time.js";

// Returns null when the status cannot be read. The error is shown in the status line.
export async function loadStatus(onDismissed) {
  const line = document.getElementById("status-line");
  try {
    const status = await getJson("api/status");
    setHomeZone(status.timeZone);
    line.replaceChildren(...statusItems(status, onDismissed));
    return status;
  } catch (error) {
    line.replaceChildren(problemFrom(error));
    return null;
  }
}

// Nothing shows when everything is in place.
function statusItems(status, onDismissed) {
  const items = [];
  if (status.dryRun) {
    items.push(chip("Dry run — nothing is switched", "warning"));
  }

  if (!status.ai) {
    items.push(chip("AI not set up", "warning"));
    items.push(element("span", "status-hint", "Add a provider under Settings"));
  }

  if (!status.priceSensor) {
    items.push(chip("No price sensor", "warning"));
  }

  if (status.priceNotice) {
    items.push(...noticeItems(status.priceNotice, onDismissed));
  }

  return items;
}

// A notice about the price reading, such as "Price reading updated". The user can dismiss it, and the page refreshes.
function noticeItems(notice, onDismissed) {
  const dismiss = button("Dismiss", async () => {
    try {
      await dismissNotice(notice.id);
      await onDismissed();
    } catch (error) {
      document.getElementById("status-line").append(problemFrom(error));
    }
  });
  dismiss.className = "chip-dismiss";
  return [chip(notice.text, notice.tint), dismiss];
}
