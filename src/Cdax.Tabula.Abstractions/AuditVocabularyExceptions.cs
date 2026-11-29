namespace Cdax.Tabula;

/// <summary>Thrown when an audit call uses an operation kind that no module registered.</summary>
public sealed class UnknownAuditOperationException : Exception
{
    /// <summary>Creates the exception for an unregistered kind.</summary>
    /// <param name="kind">The kind that was not found.</param>
    public UnknownAuditOperationException(string kind)
        : base($"Audit operation '{kind}' is not registered.")
    {
        Kind = kind;
    }

    /// <summary>The unregistered kind.</summary>
    public string Kind { get; }
}

/// <summary>Thrown when an audit entry omits a payload field its operation requires.</summary>
public sealed class MissingAuditPayloadFieldException : Exception
{
    /// <summary>Creates the exception for a missing field.</summary>
    /// <param name="kind">The operation kind of the entry.</param>
    /// <param name="field">The required field that was missing.</param>
    public MissingAuditPayloadFieldException(string kind, string field)
        : base($"Audit operation '{kind}' requires payload field '{field}'.")
    {
        Kind = kind;
        Field = field;
    }

    /// <summary>The operation kind of the entry.</summary>
    public string Kind { get; }

    /// <summary>The missing field.</summary>
    public string Field { get; }
}
