import { loadInventory } from "./inventory.js";

// The Home card that invites the user to go through the devices. It shows only while the inventory has never run and an AI
// is set up. The × hides it for good in this browser, and that choice is kept in localStorage.
const HIDDEN_KEY = "grubbling.inventoryCardHidden";

// Wired once, when the app starts. The card itself is plain HTML in the Home page.
export function initInventoryCard() {
  document.getElementById("inventory-card-hide").addEventListener("click", hideForGood);
}

// Called each time the Home tab refreshes. A failed read hides the card, and the reason goes to the console.
export async function showInventoryCard() {
  const card = document.getElementById("inventory-card");
  if (hiddenHere()) {
    card.hidden = true;
    return;
  }

  try {
    const view = await loadInventory();
    card.hidden = !(view.state === "never" && view.aiReady);
  } catch (error) {
    console.error(error);
    card.hidden = true;
  }
}

function hideForGood() {
  rememberHidden();
  document.getElementById("inventory-card").hidden = true;
}

// Some browsers block storage in private windows. Then the card simply shows again next time, and nothing else breaks.
function hiddenHere() {
  try {
    return localStorage.getItem(HIDDEN_KEY) === "yes";
  } catch (error) {
    console.error(error);
    return false;
  }
}

function rememberHidden() {
  try {
    localStorage.setItem(HIDDEN_KEY, "yes");
  } catch (error) {
    console.error(error);
  }
}
