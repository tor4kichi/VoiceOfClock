using CommunityToolkit.Mvvm.ComponentModel;
using I18NPortable;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VoiceOfClock.Core.Models;

namespace VoiceOfClock.ViewModels;


public sealed partial class SoundSelectionItemViewModel : ObservableObject
{
    public SoundSelectionItemViewModel()
    {
        SoundContent = string.Empty;
    }

    public SoundSourceType SoundSourceType { get; init; }

    [ObservableProperty]
    public partial string SoundContent { get; set; }

    public string? Label { get; init; }
}
