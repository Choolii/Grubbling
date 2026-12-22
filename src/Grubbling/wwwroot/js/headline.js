// The Home headline is the first sentence of the day plan's outlook, and the rest goes under it. Pure, so it can be tested.

// Over this many characters the headline takes a smaller size, so it does not fill a phone screen.
const LONG_HEADLINE = 110;

// A full stop after one of these does not end a sentence.
const SHORT_FORMS = /\b(e\.g|i\.e|approx|ca|kl|bl\.a|t\.ex|vs)\.$/i;

// The first sentence, and what comes after it. A dot inside a number, such as "19.5", has no space after it and so ends nothing.
export function splitOutlook(outlook) {
  const text = (outlook ?? "").trim();
  for (const match of text.matchAll(/[.!?](?=\s+[\p{Lu}\d"'(])/gu)) {
    const first = text.slice(0, match.index + 1);
    if (!SHORT_FORMS.test(first)) {
      return { headline: first, rest: text.slice(first.length).trim() };
    }
  }

  return { headline: text, rest: "" };
}

export function isLong(headline) {
  return headline.length > LONG_HEADLINE;
}
