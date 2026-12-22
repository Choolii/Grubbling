// The filters above the instruction list. Each one keeps the instructions that match it, and its count shows on its label.
const SETTLED = new Set(["active", "paused"]);

export const FILTERS = [
  { key: "all", label: "All", keeps: () => true },
  { key: "goals", label: "Goals", keeps: instruction => Boolean(instruction.goal) },
  { key: "rules", label: "Rules", keeps: instruction => Boolean(instruction.rule) && !instruction.isLimit },
  { key: "limits", label: "Limits", keeps: instruction => instruction.isLimit === true },
  { key: "adjust", label: "Adjust", keeps: instruction => Boolean(instruction.adjustment) },
  // Drafts are the ones that still need the user: a draft, a ready one, one with questions, or an invalid one.
  { key: "drafts", label: "Drafts", keeps: instruction => !SETTLED.has(instruction.status) }
];

// The filter named in the hash, or "all" when the name is not one of them.
export function filterKeyOf(sub) {
  return FILTERS.some(filter => filter.key === sub) ? sub : "all";
}

export function filterByKey(key) {
  return FILTERS.find(filter => filter.key === key);
}
