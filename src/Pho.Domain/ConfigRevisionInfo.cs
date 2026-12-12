using System;

namespace Pho.Domain;

/// <summary>
/// One entry of the configuration history as a list shows it: its sequence position, when it was
/// made and its human-readable summary — without the stored configuration. See SPEC.md H-1.
/// </summary>
public sealed record ConfigRevisionInfo(int Sequence, DateTimeOffset CreatedAt, string Summary);
