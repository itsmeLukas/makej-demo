namespace Makej.Api.Features.AiCommands;

public enum CommandOutcome
{
    CreateJob = 0,
    NeedsClarification = 1,
    Unsupported = 2,
    MultipleActions = 3
}
