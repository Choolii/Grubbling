// A picture of when an active goal or adjustment will run: the coming prices with the planned times highlighted.
import { getJson } from "./api.js";
import { element } from "./dom.js";
import { loadPlans, plannedBlocks } from "./instruction-next.js";
import { readSlots } from "./price-chart.js";
import { priceStrip } from "./timeline-strip.js";
import { dayKey } from "./time.js";

const CAPTION = "Today's and coming prices. The planned times are highlighted.";

// Nothing at all when there is no plan or no price to draw it against.
export async function whenLines(instruction) {
  if (instruction.status !== "active" || !(instruction.goal || instruction.adjustment)) {
    return [];
  }

  const [plans, prices] = await Promise.all([loadPlans(), getJson("api/prices")]);
  const today = dayKey(new Date());
  const slots = readSlots(prices.slots).filter(slot => dayKey(new Date(slot.start)) >= today);
  const blocks = plannedBlocks(instruction, plans);
  if (slots.length === 0 || !blocks.some(block => overlaps(block, slots))) {
    return [];
  }

  const wrap = element("div", "when");
  wrap.append(element("p", "section-label", "When it runs"), priceStrip(slots, blocks, CAPTION));
  return [wrap];
}

function overlaps(block, slots) {
  return slots.some(slot => Date.parse(block.startUtc) < slot.end && Date.parse(block.endUtc) > slot.start);
}
