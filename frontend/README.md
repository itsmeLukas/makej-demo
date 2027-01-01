# Makej — frontend

React, TypeScript and Vite. Use Node.js 24 and run the commands in `frontend/`. The [main README](../README.md#quick-start) describes the complete local setup.

| Command | Purpose |
| --- | --- |
| `npm ci` | Install the exact locked dependencies. |
| `npm run dev` | Start the development server at `http://localhost:5173`; `/api` is forwarded to `https://localhost:7156`. |
| `npm test` | Run the tests once. |
| `npm run lint` | Run the linter; warnings are errors. |
| `npm run build` | Check types and build into `backend/src/Makej.Api/wwwroot`. Git ignores this folder, each build replaces its content, and the API does not serve it. |

## Voice input and speech

- Browsers allow the microphone only on HTTPS and `localhost`.
- Hold the microphone button with the mouse, a finger, Space or Enter. Releasing outside the button, pressing Escape or switching windows discards the recording.
- The transcript only fills the text field. The user edits and submits it.
- The proposal is read by a Czech voice from the browser or operating system. Some browsers may use a remote speech service. Without a Czech voice, the text stays on the screen.
