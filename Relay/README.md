# Relay 2.2 for Windows | Testing edition

Relay is an independent companion for supported local ChatGPT Work and Codex conversations on Windows x64. The ZIP contains an unsigned portable desktop app, an optional local plugin executable and the buildable source. No administrator access is required by Relay.

On first run Relay registers for Windows sign-in and waits quietly in the tray. Planner > Connect lets you turn startup off and preview, adjust or mute the descending attention sound and rising completion chime.

## First five minutes

1. Exit Relay 1.1 from its tray menu. Extract this whole ZIP to a permanent folder. Keep RelayBridge.exe beside Relay.exe.
2. Open the ChatGPT Windows app and a local Work or Codex conversation. Open Relay.exe. Leave ChatGPT running and the PC awake. Browser and cloud-only conversations are outside the monitor.
3. Look for Shared session or Local session. If neither appears, check the signed-in account, the Microsoft Store app version and whether a local Codex conversation is available. A shared session is needed for approval requests. An unsupported account or missing permission signal can leave a retry on hold.
4. Try the compact arrow. It shows the lower remaining percentage from the available usage windows. Dragging the title bar detaches Relay. Click a task name to open its local Codex conversation if the desktop link handler is installed.
5. Open Planner. The four tabs are Planner, Coach, Report and Connect. Try Coach with a draft. No prompt is sent by the editor. Click Copy draft after checking the result. The main panel's Usage insights shows the data behind the suggestions.

## If a task is waiting for approval

A permission request pauses an existing turn. Sending a new message cannot answer it. In Shared session, Relay subscribes to active tasks, checks for outstanding requests, and verifies current account, task, turn, reviewer, idle time and permissions again before a one-time reply. The last review and whether the approval wait cleared appear in Report. A cleared wait alone is not proof that the requested operation succeeded.

* Open Help to inspect the number of active subscriptions and requests. If Relay says Local session or shows no live approval details, open the relevant desktop conversation and try Reconnect. Some app versions do not forward requests to other clients. Relay cannot answer what it cannot verify.
* Set the idle delay in Planner > Connect. Choose 30 seconds, one minute, two minutes (default) or five minutes. Input anywhere on the PC restarts this timer.
* The monitor shows Open for pending reviews. This opens the chat for you to make the decision. A file change, network request, general access grant, unsupported command, extra privilege or answer stays manual. A prompt with several choices is eligible only for an exact permitted check with an explicit one-time option. Relay never selects a permanent or session-wide rule.
* Help > Copy status copies a local diagnostic summary without chat titles, identifiers, paths, command arguments, or prompt text. It never uploads the summary automatically.

## Before leaving your desk

New eligible usage interruptions can resume automatically in Day mode. For testing with observation only, set a chat to Hold or pause Relay globally. Turn off Away approvals on the main panel if you want to review every request yourself. The X button hides Relay. Use Exit Relay in the tray menu to quit. Minimize hides it in the notification area.

In Planner, choose a priority for each conversation. Hold prevents both retries and approvals. Check the chats for tonight, set a reserve and local stop time, then click Start overnight. The checkboxes alone do not activate the schedule. If you change the selection during the night, restart the plan to apply it. A plan only continues interrupted work. It cannot begin an arbitrary idle conversation. For an older pause, use Watch on the monitor.

Reserve and priority changes take effect immediately, including in Day mode. Relay considers higher priority eligible tasks first and waits for active work or uncertain delivery. A blocked task can yield to another eligible chat. The reserve is a threshold for new Relay actions based on reported usage. It cannot predict the size of a request or cap a running task. A stop time blocks new Relay actions without stopping ChatGPT's ongoing work or unsending a queued message. After the deadline, a restart during a plan or an account change during a plan, review Report and explicitly restore Day mode or start another plan.

Report records observed status changes, including completed turns, approvals, failures and unconfirmed delivery. It cannot infer that an entire project is complete. Compare the conversation with the report before relying on it unsupervised.

## How recovery works

Relay verifies the package identity and uses the bundled Codex tools. It checks up to 64 recent desktop conversations plus pending tasks. It looks for the most recent structured usage failure or an exact matching legacy terminal error record. It ignores ordinary message text, cancellations and policy refusals. It waits for a known reset when present and for a fresh positive ordinary-usage response. It never buys usage or switches accounts or models.

Relay rechecks the account, latest turn, quota and message queue, then saves a receipt and asks Codex to queue the following text in that chat.

> Please continue the unfinished task from the last interruption. Keep the original scope and permissions. Check what is already done before acting. Do not repeat completed actions or treat this as permission for new actions. If finished, stop.

Relay distinguishes a queued message from a matching active, completed, interrupted or failed turn. Unconfirmed delivery needs review. It never automatically resends the same interruption. Receipts limit attempts per chat to one every 15 minutes, two per hour and five per rolling day. Resuming uses normal plan capacity and existing permissions. Skip suppresses one interruption.

Connection retries are off initially. In Connect you can enable one attempt after at least 90 seconds for a newly failed connection with a verified text-only turn and no recorded tool calls or responses. Missing history prevents this action. A task with no observed progress for 15 minutes is flagged for review. Relay does not kill processes or restart active work.

Away approvals start enabled and the setting is saved. After the idle delay, Relay may accept an exact, single-use local check of time, time zone, current folder, culture, UI culture, Windows or PowerShell version, processor count or OS bitness. Only structured manual-review requests on a shared session qualify. No screen clicking, natural-language approval, network grant, file change, generic shell permission or permanent permission. The limit is six per hour within a run. The original app's separate review settings remain in effect.

## Usage and privacy

The forecast learns from intervals with active work and stable usage windows, using up to 180 intervals per window from the past seven days. It needs at least five minutes and a change of at least two percentage points. It extrapolates time to reserve or limit at the recent rate. Other activity on the account can affect the estimate. Quota windows can reset sooner.

Insights compares up to eight local chats updated within a week. Totals can include older messages. Tokens include cached input, tool results and reasoning where available. They cannot establish GPU time, exact quota cost or whether a task was worthwhile. Prompt excerpts and titles can appear on screen. The Coach uses local heuristics. Check its draft for changes, especially repeated lines or quoted material.

Relay reads local session metadata, usage and matching local log tails. Preferences, hashed identifiers, receipts, usage samples, event summaries and optional notification settings are stored under %LOCALAPPDATA%\RelayForChatGPT. Clear that folder only after exiting and only if you intend to forget existing retry protection. Report and usage history are bounded. The app does not copy full chats into the report.

## Optional integrations

- **Windows**. Connect can register the current executable for your Windows sign-in. It waits in the tray for ChatGPT. Disable this setting before moving or deleting the folder. Appearance follows Windows or your Light or Dark override. Dragging detaches the panel. Re-enable following in Connect.
- **Phone**. Enable alerts in Connect, subscribe to the generated private topic in the ntfy mobile app and press Test. The public ntfy.sh service receives your IP, topic, timing and a generic message. Anyone with the topic can read or spoof alerts. Disabling and re-enabling creates a different topic. No remote commands are accepted. For supported desktop tasks, use ChatGPT's own Remote tab on your phone to review the actual request. Alerts are rate limited and delivery depends on the service and device settings.
- **Plugin**. Click Install plugin in Connect, then enable sharing and start a new local Codex chat. Installation registers a local marketplace called relay-local and plugin relay. Try “Use Relay to show my remaining capacity and the largest token counts.” Then try “Propose a plan for task 1 with high priority until 07:00 and a 20% reserve.” Review the draft in Planner. Proposals cannot approve anything or start a schedule automatically.
- **Sharing**. Local MCP tools offer current status, usage signals and a proposed plan. Titles are off unless selected. Shared summaries live in a per-user local file, can be read by other software under your user account and expire for plugin access after 30 seconds without refresh. A tool response becomes part of the requesting chat. Sharing stops at pause, disconnect or exit. Remove the plugin in Connect before moving the folder.
- **Compatibility**. Plugin support depends on workspace policy and the bundled CLI. If registration fails, check the Plugins page for relay-local. When permitted, the CLI commands from a terminal with Codex installed are `codex plugin marketplace add "$env:LOCALAPPDATA\RelayForChatGPT\catalog-v2"` and `codex plugin add relay@relay-local` in PowerShell. The catalog is generated when you click Install. Alternatively, configure a local stdio MCP server with the absolute path of RelayBridge.exe and no arguments. Use only one method. No API key or open network port is needed.

## Build and testing

Run source\build.ps1 in PowerShell on 64-bit Windows with .NET Framework 4.8. The script compiles both binaries, exercises test fixtures, renders the sample panels and calculates the executable checksum. Preview images use synthetic data. GitHub CI also checks Windows startup and tests a clean Codex profile. None of those checks exercises a real paid account, live approval prompt, usage reset, phone or personal conversation.
