# 004 — Turn-based AI commands

**Status:** implemented in this snapshot for `CreateJob`. Replaces an earlier realtime voice direction.

**Context:** Users should be able to create a job by voice in Czech. A realtime prototype proved that a live conversation was technically possible, but pronunciation sounded unnatural, playback through laptop speakers was unreliable, and the session handling was complex and hard to test. Its cost was also a poor fit for short commands.

**Decision:** Use separate, explicit steps: push-to-talk recording, speech-to-text, an editable transcript, submission by the user, structured model output, C# validation, a stored proposal and confirmation in the UI. Access the model through `IChatClient` and request a typed result with a JSON schema, without tool calling. The sentence read aloud is a fixed template filled with the validated job name, not text written by the model.

**Alternatives:** Keep the realtime conversation, which may still suit hands-free use. Let the model call application tools directly, which would move control over business changes closer to the model.

**Trade-offs:** The flow is easier to test, explain and limit, and a wrong transcript or interpretation cannot change data by itself. It needs more steps and is not a conversation: when something is missing, the user edits the command and submits it again. Speech and text are processed by external providers, so data location and retention must be resolved before any real customer data is used.

**Evidence:** The AiCommands and AiProposals feature folders, their endpoint tests, and the aiCommands frontend feature.
