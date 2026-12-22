// What the user chose on the plan card. It is kept here, outside the page, so a refresh does not reset it.
export const planState = {
  // "near" is today and tomorrow, "all" adds the forecast days after them.
  range: "near",
  selectedKey: null,
  openFolds: new Set(),
  // Where the chart was scrolled to. Null means it has not been shown yet, so it starts where now is in sight.
  scrollLeft: null
};
