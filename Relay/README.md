# Relay for ChatGPT 1.1

Relay is an independent companion for the ChatGPT Windows app. Its always-on-top panel can be collapsed or moved to the system tray. It works with supported local ChatGPT Work and Codex sessions. Browser chats and cloud-only tasks are outside its scope.

## Start

1. Extract the download. Open ChatGPT for Windows, sign in and open the local conversation you want to continue.
2. Run Relay.exe as your usual user. No administrator privileges, browser extension or separate API key are needed. The executable is unsigned.
3. Keep the computer awake and ChatGPT open. New usage pauses are watched automatically. Select **Watch** for an earlier pause that is listed. **Skip** suppresses one interruption. **Pause** suspends monitoring and approvals.
4. Use the pin to change the always-on-top setting. The arrow switches to compact view. Minimize hides the window in the system tray. Click the tray icon to restore it. Closing with X exits Relay.

## What happens after a limit

Relay reads usage and local task status through the Codex tools included in supported Windows Store builds. It looks at up to 32 recent interactive conversations, plus tasks already pending. A structured usage error must be the most recent result. An exact terminal error record can also identify a usage stop on older local histories. An unrelated error, a cancellation, or an assistant message mentioning a limit will not trigger a continuation.

Relay waits for the known reset and a current positive confirmation of ordinary usage. It waits longer if either monitored window is still blocked. If ChatGPT omits the required confirmation, Relay waits. It does not buy credits, switch accounts, change models or redeem a reset.

Before sending, Relay rechecks the account, conversation, most recent turn and message queue. It saves a local marker before asking Codex to queue this message in the same chat:

> Please continue the unfinished task from where the usage limit stopped it. Keep the original scope and permissions. Check what is already done before acting. Do not repeat completed actions or treat this as permission for new actions. If finished, stop.

Delivery can require reopening a chat. A queue confirmation alone cannot establish that the task resumed. Check ChatGPT if the status is uncertain. A failed send is not automatically repeated. Each chat has a 15-minute cooldown and a cap of five attempts per rolling day. Continued work can use your normal plan allowance and retains the permissions already granted to ChatGPT.

## Usage insights

Use **Usage insights** and the arrows to compare up to eight local chats updated in the last seven days, sorted by available total tokens. Counts can cover earlier history as well. The colored bar separates new input, cached input and output. Reasoning tokens are included in output. The largest request is determined by changes in cumulative counts when reliable baselines are available. An incomplete history can leave gaps. The highlighted request may differ from the request with repeated tool failures.

Relay can flag repeated instructions, tool retries, unusually long prompts, large uncached context, substantial reasoning and long generated output. These are heuristics. Input also includes context and tool output. Token totals cannot reveal exact GPU time or the percentage of your plan a particular prompt consumed. Any credit estimate comes from the account service. Use **Copy suggestion** to take a proposed instruction and replace the bracketed text yourself. Nothing is sent automatically by this feature.

## Away approvals

The switch starts on for each run. After two minutes without keyboard or mouse input, Relay can accept certain exact read-only local commands once per request. These check the time, time zone, current location, PowerShell version or Windows version. The narrow list uses a system executable path and fixed arguments. No file-edit, upload, deletion, network, shell chain, session-wide approval or human-only request is accepted by Relay. It issues at most six approvals per hour.

This requires a shared Codex service that forwards structured requests for an active task using manual review. A local-only connection can monitor tasks but cannot handle approvals. Relay does not click on-screen permission buttons, make choices about natural-language questions or override ChatGPT's own review settings.

## Privacy and limits

Relay reads local chat metadata, usage counters and the tail of matching local session files. Usage insights can show a short prompt excerpt and a title on screen. Only hashed attempt records persist under the current user's LocalAppData folder in RelayForChatGPT/receipts. ChatGPT keeps its usual logs and conversation history. No external model is used to analyze chats. Calls to ChatGPT's service are handled by Codex.

This build depends on local interfaces that may vary by Windows app release and account type. If no supported session is available the related action waits. Automated tests use fixtures. They do not prove that every account permits unattended resumption.

## Build from source

The source folder contains a PowerShell build script for the .NET Framework compiler included with supported 64-bit Windows systems. Run build.ps1 from PowerShell. It compiles the application and test program, runs logic and panel checks, generates synthetic previews and records the executable's SHA-256 digest. No real account is used by the tests.
