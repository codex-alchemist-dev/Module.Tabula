using System.Text.RegularExpressions;

namespace Cdax.Tabula;

/// <summary>
/// Rules for changing retention and for recording a purge run. A retention change that shortens a window is never silent:
/// it needs a reason label, and the run that uses it is recorded with that label.
/// </summary>
public static partial class AuditRetentionChanges
{
    /// <summary>Whether moving from <paramref name="current"/> to <paramref name="proposed"/> keeps rows for a shorter time.</summary>
    /// <param name="current">The rule in force.</param>
    /// <param name="proposed">The rule being set.</param>
    /// <exception cref="ArgumentNullException">A rule is null.</exception>
    public static bool IsShortening(AuditRetentionRule current, AuditRetentionRule proposed)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(proposed);

        if (proposed.Mode == RetentionMode.Indefinite)
        {
            return false;
        }

        if (current.Mode == RetentionMode.Indefinite)
        {
            return true;
        }

        return proposed.Days < current.Days;
    }

    /// <summary>
    /// Throws when a change shortens retention without a valid reason label. A change that does not shorten needs no label.
    /// </summary>
    /// <param name="current">The rule in force.</param>
    /// <param name="proposed">The rule being set.</param>
    /// <param name="reasonLabel">Slug stating why the shortening is needed, or null.</param>
    /// <exception cref="ArgumentException">The change shortens retention and the label is missing or malformed.</exception>
    public static void RequireOverride(AuditRetentionRule current, AuditRetentionRule proposed, string? reasonLabel)
    {
        if (!IsShortening(current, proposed))
        {
            return;
        }

        if (reasonLabel is null || !LabelPattern().IsMatch(reasonLabel))
        {
            throw new ArgumentException("A shortening needs a reason label matching ^[a-z][a-z0-9_]{0,31}$.", nameof(reasonLabel));
        }
    }

    /// <summary>Checks a purge run record before it is written.</summary>
    /// <param name="run">The run to check.</param>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is null.</exception>
    /// <exception cref="ArgumentException">The run is inconsistent: a prunable-class check fails, a sequence range is reversed, a count is negative, or an override has no label.</exception>
    public static void Validate(AuditRetentionRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (!AuditRetentionPolicy.IsPrunable(run.Class))
        {
            throw new ArgumentException($"{run.Class} is never pruned, so no run can record it.");
        }

        if (string.IsNullOrWhiteSpace(run.Actor))
        {
            throw new ArgumentException("A run needs an actor.");
        }

        if (run.LastSeq < run.FirstSeq)
        {
            throw new ArgumentException("LastSeq must not be before FirstSeq.");
        }

        if (run.RowsAffected < 0)
        {
            throw new ArgumentException("RowsAffected must not be negative.");
        }

        if (run.ShortenOverride && (run.ReasonLabel is null || !LabelPattern().IsMatch(run.ReasonLabel)))
        {
            throw new ArgumentException("A run with a shortening override needs a reason label.");
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();
}
