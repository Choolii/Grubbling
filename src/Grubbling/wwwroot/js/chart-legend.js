// The key under the chart. It only lists what is drawn.
import { element } from "./dom.js";

const ENTRIES = [
  { look: "published", label: "Published price", drawn: ".chart-bar:not(.is-forecast)" },
  { look: "forecast", label: "Forecast", drawn: ".chart-bar.is-forecast" },
  { look: "expensive", label: "Expensive, says the AI", drawn: ".band-expensive" },
  { look: "cheap", label: "Cheap, says the AI", drawn: ".band-cheap" },
  { look: "use", label: "Planned run or change", drawn: ".block-use" },
  { look: "hold", label: "Holds back", drawn: ".block-hold" }
];

export function legendNode(chart) {
  const legend = element("div", "chart-legend");
  for (const entry of ENTRIES.filter(entry => chart.querySelector(entry.drawn))) {
    const item = element("span", "legend-item");
    item.append(element("span", `legend-swatch legend-${entry.look}`), entry.label);
    legend.append(item);
  }

  return legend;
}
