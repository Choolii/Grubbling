# Security

Grubbling controls devices in people's homes and stores AI keys, so security problems matter.

## Reporting a problem

Please **do not open a public issue** for a security problem. Use GitHub's private reporting instead: on the
repository's **Security** tab, choose **Report a vulnerability**. Only the maintainer sees the report.

Helpful to include: what an attacker could do, how to reproduce it, and which version you tested.

You will get an answer as soon as the maintainer can. This is a one-person alpha project, so there is no fixed time.

## What counts

For example:

- a way to make Grubbling control a device it should not, such as a protected device or one an agent has no right to;
- a way to read the AI keys or other data from outside Home Assistant's login;
- the AI being able to call a device past the code's checks, such as a device or service the user did not approve.

## Known and by design

- **The direct API on port 8099 has no login of its own.** Calls that do not come through Home Assistant's login are
  refused, other add-ons included, unless the user turns on `direct_api`. It is off by default, and the README says to keep it off.
  The panel goes through Home Assistant's login.
- **AI keys are stored in plain text** in the add-on's `/data/providers.json`, which Home Assistant backups include.
  Use encrypted backups.
- **What you write and the states of the devices involved are sent to the AI provider you choose.** Use a local model
  if that matters to you.

## Supported versions

Only the newest version gets fixes while Grubbling is in alpha.
