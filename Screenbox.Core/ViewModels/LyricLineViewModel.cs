using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Screenbox.Core.Models;

namespace Screenbox.Core.ViewModels;

/// <summary>Presentation state for one timed lyric line.</summary>
public sealed partial class LyricLineViewModel(LyricLine line) : ObservableObject
{
    /// <summary>The line's playback timestamp.</summary>
    public TimeSpan Time { get; } = line.Time;

    /// <summary>The lyric and any simultaneous translation.</summary>
    public string Text { get; } = line.Text;

    /// <summary>Whether this is the line at the current playback position.</summary>
    [ObservableProperty] public partial bool IsCurrent { get; set; }
}