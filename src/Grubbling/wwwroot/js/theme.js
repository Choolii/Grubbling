// When Grubbling runs inside Home Assistant's panel, it copies Home Assistant's live colours, so it looks like part of it.
// Outside a frame, or when the parent page cannot be read, the defaults in css/tokens.css stay in place.

const THEME_NAMES = [
  "--primary-color",
  "--accent-color",
  "--primary-background-color",
  "--secondary-background-color",
  "--card-background-color",
  "--primary-text-color",
  "--secondary-text-color",
  "--disabled-text-color",
  "--divider-color",
  "--error-color",
  "--warning-color",
  "--success-color",
  "--info-color",
  "--state-icon-color",
  "--app-header-background-color",
  "--app-header-text-color"
];

// Read once at start. A theme change in Home Assistant needs a reload of the panel, which is fine for now.
export function copyHomeAssistantTheme() {
  const haStyle = readHomeAssistantStyle();
  if (!haStyle) {
    return;
  }

  const copied = {};
  for (const name of THEME_NAMES) {
    const value = haStyle.getPropertyValue(name).trim();
    if (value) {
      copied[name] = value;
      document.documentElement.style.setProperty(name, value);
    }
  }

  useHeaderFallbacks(copied);
  markLightOrDark(copied["--primary-background-color"]);
}

// Home Assistant does not always set the header colours. Without this, the header would keep Grubbling's own colours,
// which follow the operating system's dark mode rather than Home Assistant's theme.
function useHeaderFallbacks(copied) {
  const style = document.documentElement.style;

  if (!copied["--app-header-background-color"] && copied["--card-background-color"]) {
    style.setProperty("--app-header-background-color", copied["--card-background-color"]);
  }

  if (!copied["--app-header-text-color"] && copied["--primary-text-color"]) {
    style.setProperty("--app-header-text-color", copied["--primary-text-color"]);
  }
}

// Home Assistant's theme can be dark while the operating system is light, or the other way round, so data-dark says what
// the real background is. Without a colour to judge, it stays off and the operating system decides.
function markLightOrDark(background) {
  const rgb = background ? computedRgb(background) : null;
  if (rgb) {
    document.documentElement.dataset.dark = String(isDark(rgb));
  }
}

// Black and white text read equally well on a background with a luminance of about 0.18. Below that it counts as dark.
export function isDark([red, green, blue]) {
  return 0.2126 * linear(red) + 0.7152 * linear(green) + 0.0722 * linear(blue) < 0.18;
}

function linear(channel) {
  const value = channel / 255;
  return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
}

// The browser reads the colour, so hex, rgb(), hsl() and colour names all work.
function computedRgb(colour) {
  const probe = document.createElement("span");
  probe.style.color = colour;
  if (!probe.style.color) {
    return null;
  }

  document.body.append(probe);
  const computed = getComputedStyle(probe).color;
  probe.remove();
  return parseRgb(computed);
}

// "rgb(17, 17, 17)", "rgba(...)", or "color(srgb 0.1 0.1 0.1)", which a color-mix() gives. Null for anything else.
export function parseRgb(text) {
  const numbers = text.match(/-?[\d.]+/g)?.map(Number) ?? [];
  if (numbers.length < 3) {
    return null;
  }

  if (text.startsWith("rgb")) {
    return numbers.slice(0, 3);
  }

  if (text.startsWith("color(srgb")) {
    return numbers.slice(0, 3).map(value => value * 255);
  }

  return null;
}

// Null when there is nothing to copy from. The reason is logged, so a missing theme is easy to diagnose.
function readHomeAssistantStyle() {
  try {
    const haElement = window.parent?.document?.querySelector("home-assistant");
    if (!haElement) {
      console.info("Grubbling is not inside Home Assistant. Using its own colours.");
      return null;
    }

    return getComputedStyle(haElement);
  } catch (error) {
    // Reading the parent page is refused when it is on another origin.
    console.info("Home Assistant's colours cannot be read from here. Using Grubbling's own colours.", error);
    return null;
  }
}
