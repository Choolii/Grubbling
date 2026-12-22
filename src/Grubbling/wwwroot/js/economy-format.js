// Money is shown with two decimals, as the prices are. A value that is null is unknown, so the text says that instead of 0.
export function moneyText(value, currency, unknownText) {
  if (value === null) {
    return unknownText;
  }

  const amount = value.toFixed(2);
  return currency ? `${amount} ${currency}` : amount;
}

export function countText(value) {
  return value.toLocaleString();
}

// Energy is shown with one decimal, in kWh.
export function kwhText(value) {
  return `${value.toFixed(1)} kWh`;
}
