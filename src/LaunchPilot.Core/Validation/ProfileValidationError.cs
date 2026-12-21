namespace LaunchPilot.Core.Validation;

public sealed record ProfileValidationError(
    string Code,
    string FieldPath,
    string Message
);