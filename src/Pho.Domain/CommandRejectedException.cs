using System;
using System.Collections.Generic;

namespace Pho.Domain;

/// <summary>
/// A configuration change that was refused — invalid input or an unknown id — before anything was
/// changed. <see cref="Errors"/> holds the same messages the admin interface shows.
/// </summary>
public sealed class CommandRejectedException : Exception
{
    public CommandRejectedException(IReadOnlyList<string> errors)
        : base(string.Join(" ", errors))
    {
        Errors = errors;
    }

    public CommandRejectedException(string error) : this(new[] { error })
    {
    }

    public IReadOnlyList<string> Errors { get; }
}
