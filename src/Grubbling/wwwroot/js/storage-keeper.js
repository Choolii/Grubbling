import { addReadyMadeAgent, loadAgents } from "./agent-api.js";
import { button, element, problemFrom } from "./dom.js";

// The name the ready-made Storage keeper agent is given when it is added. The page finds the agent by this name.
const KEEPER_NAME = "Storage keeper";

// The line under the requests: the Storage keeper agent and its last run, or a button that adds it when there is none.
export async function keeperPanel() {
  const box = element("div", "storage-keeper");
  await drawKeeper(box);
  return box;
}

async function drawKeeper(box) {
  try {
    const agents = await loadAgents();
    const keeper = agents.find(view => view.agent.name === KEEPER_NAME);
    if (!keeper) {
      box.replaceChildren(
        element("p", "muted", "The Storage keeper looks at the disk once a day and asks you before it changes anything."),
        button("Add the Storage keeper agent", () => addKeeper(box))
      );
      return;
    }

    box.replaceChildren(element("p", "muted", `${KEEPER_NAME}: ${lastRunWords(keeper.lastRunUtc)}`));
  } catch (error) {
    box.replaceChildren(problemFrom(error));
  }
}

async function addKeeper(box) {
  try {
    await addReadyMadeAgent("storage");
    await drawKeeper(box);
  } catch (error) {
    box.append(problemFrom(error));
  }
}

function lastRunWords(lastRunUtc) {
  if (!lastRunUtc) {
    return "not run yet.";
  }

  return `last ran ${new Date(lastRunUtc).toLocaleString()}.`;
}
