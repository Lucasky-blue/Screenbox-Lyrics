using System;

namespace Screenbox.Core.Models;

/// <summary>A synchronized line of lyrics, including simultaneous translations.</summary>
public sealed record LyricLine(TimeSpan Time, string Text);