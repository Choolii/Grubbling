# Connect an MCP client

An MCP client, such as an AI assistant, can ask Grubbling what it planned and did. The steps use
[Hermes](https://hermes-agent.nousresearch.com/docs/user-guide/features/mcp) as the example. Any client that speaks
Streamable HTTP and sends a bearer token works the same way.

1. In Grubbling, open Settings → MCP and add a client named after the assistant, such as Hermes. Copy its token when it appears: Grubbling keeps only a hash and will not show it again. "New token" on the client rotates it, and "Remove" takes the client away without touching other clients. Enable MCP on that page. The token is separate from the Home Assistant token. A token made before clients existed keeps working as the client "Earlier token".
2. Decide where Hermes runs before enabling the port. The add-on's `8098/tcp` port is unpublished by default. Publish it in Home Assistant's add-on Network settings only on the network Hermes can reach. Grubbling serves plain HTTP; use a trusted local container route or an HTTPS reverse proxy when traffic crosses a network.
3. Set `GRUBBLING_MCP_TOKEN` in Hermes' `.env` to the copied token and add this to its MCP configuration. Replace the URL with the route Hermes can reach:

```yaml
mcp_servers:
  grubbling:
    url: "https://<MCP_HOST>/mcp"
    headers:
      Authorization: "Bearer ${GRUBBLING_MCP_TOKEN}"
    enabled: true
    timeout: 120
    tools:
      resources: false
      prompts: false
```

For a trusted same-host route with no TLS proxy, the URL can use `http://<MCP_HOST>:8098/mcp`. Do not send the bearer token over an untrusted network without HTTPS.

Then reload Hermes MCP servers (`/reload mcp`) and confirm that `get_day_plan`, `list_instructions`, `get_timeline`, `get_latest_review`, `list_agents` and `get_memory` are available. Keep the existing Home Assistant MCP server enabled as a separate server; ask Hermes to use Grubbling's recorded events and the Home Assistant server's current state together.

## Reading and changing

The MCP tools mirror the web page: each one calls the page's own API, so it reads and checks exactly what the page does.
A client only reads until "May change" is ticked for it on Settings → MCP. Then it can also make the page's changes,
such as pausing or deleting an instruction, and each change shows on the timeline as "<client> via MCP". AI providers
and models, MCP's own settings, and approving an agent's device actions are not tools, on purpose.

The chat with Grubbling on the Messages tab can use the tools that read too, whether MCP is on or not. It looks one up when it
needs it. Two are left out: `get_agent_messages`, which marks messages as read, and `suggest_agent_cron`, which asks the AI.

The chat can also ask for some of the changes: `create_instruction`, `answer_instruction`, `redraft_instruction`,
`activate_instruction`, `pause_instruction`, `clear_override`, `remake_day_plan`, `run_agent` and `add_home_note`. There, calling one only makes a card.
The change runs when the user presses Approve, and shows on the timeline as "You, in the chat".
