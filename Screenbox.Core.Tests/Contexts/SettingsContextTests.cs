using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.UI.Xaml;

namespace Screenbox.Core.Tests.Contexts;

public partial class SettingsContextTests
{
    [Test]
    public async Task MusicPresentationStyle_DefaultAndInvalidValues_UseClassic()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);
        await Assert.That(context.MusicPresentationStyle).IsEqualTo(MusicPresentationStyle.Classic);
        storage.SetValue("Player/MusicPresentationStyle", 999);
        context = new PlayerSettingsContext(storage);
        await Assert.That(context.MusicPresentationStyle).IsEqualTo(MusicPresentationStyle.Classic);
        context.MusicPresentationStyle = (MusicPresentationStyle)(-1);
        await Assert.That(storage.GetValue("Player/MusicPresentationStyle", -1)).IsEqualTo(0);
    }

    [Test]
    [Arguments(MusicPresentationStyle.Classic)]
    [Arguments(MusicPresentationStyle.MirrorExtension)]
    public async Task MusicPresentationStyle_PersistsAndNotifiesOnce(MusicPresentationStyle style)
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);
        int changes = 0;
        string? property = null;
        context.PropertyChanged += (_, e) => { changes++; property = e.PropertyName; };
        context.MusicPresentationStyle = style;
        context.MusicPresentationStyle = style;
        await Assert.That(changes).IsEqualTo(1);
        await Assert.That(property).IsEqualTo(nameof(PlayerSettingsContext.MusicPresentationStyle));
        await Assert.That(new PlayerSettingsContext(storage).MusicPresentationStyle).IsEqualTo(style);
    }

    [Test]
    public async Task LyricsAlignment_Default_IsCenter()
    {
        var context = new PlayerSettingsContext(new MemorySettingsStorage());
        await Assert.That(context.LyricsAlignment).IsEqualTo(LyricsAlignmentOption.Center);
    }

    [Test]
    [Arguments(LyricsAlignmentOption.Center)]
    [Arguments(LyricsAlignmentOption.Left)]
    [Arguments(LyricsAlignmentOption.Right)]
    public async Task LyricsAlignment_PersistsAcrossContextsAndNotifiesOnce(LyricsAlignmentOption alignment)
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);
        int changes = 0;
        string? property = null;
        context.PropertyChanged += (_, e) => { changes++; property = e.PropertyName; };
        context.LyricsAlignment = alignment;
        context.LyricsAlignment = alignment;
        await Assert.That(changes).IsEqualTo(1);
        await Assert.That(property).IsEqualTo(nameof(PlayerSettingsContext.LyricsAlignment));
        await Assert.That(storage.GetValue("Player/LyricsAlignment", -1)).IsEqualTo((int)alignment);
        await Assert.That(new PlayerSettingsContext(storage).LyricsAlignment).IsEqualTo(alignment);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(999)]
    public async Task LyricsAlignment_InvalidStoredValue_FallsBackToCenter(int value)
    {
        var storage = new MemorySettingsStorage();
        storage.SetValue("Player/LyricsAlignment", value);
        var context = new PlayerSettingsContext(storage);
        await Assert.That(context.LyricsAlignment).IsEqualTo(LyricsAlignmentOption.Center);
        context.LyricsAlignment = (LyricsAlignmentOption)value;
        await Assert.That(storage.GetValue("Player/LyricsAlignment", -1)).IsEqualTo(0);
    }

    [Test]
    public async Task PlayerSettingsContext_WhenPropertyChanged_UpdatesStorageAndNotifies()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);

        int changeCount = 0;
        string? changedProperty = null;
        context.PropertyChanged += (s, e) =>
        {
            changeCount++;
            changedProperty = e.PropertyName;
        };

        context.RewindStep = 15;
        context.RewindStep = 15;

        await Assert.That(context.RewindStep).IsEqualTo(15);
        await Assert.That(storage.GetValue("Player/RewindStep", 0)).IsEqualTo(15);
        await Assert.That(changedProperty).IsEqualTo(nameof(PlayerSettingsContext.RewindStep));
        await Assert.That(changeCount).IsEqualTo(1);
    }

    [Test]
    public async Task GeneralSettingsContext_WhenThemeChanged_UpdatesStorageAndBroadcastsMessage()
    {
        var storage = new MemorySettingsStorage();
        var context = new GeneralSettingsContext(storage);

        PropertyChangedMessage<ElementTheme>? receivedMessage = null;
        SettingChangedMessage<GeneralSettingsContext, ElementTheme>? receivedDomainMessage = null;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<PropertyChangedMessage<ElementTheme>>(
            recipient,
            (r, m) =>
            {
                if (ReferenceEquals(m.Sender, context))
                {
                    receivedMessage = m;
                }
            });
        WeakReferenceMessenger.Default.Register<SettingChangedMessage<GeneralSettingsContext, ElementTheme>>(
            recipient,
            (r, m) =>
            {
                if (ReferenceEquals(m.Context, context))
                {
                    receivedDomainMessage = m;
                }
            });

        try
        {
            context.Theme = ElementTheme.Dark;

            await Assert.That(context.Theme).IsEqualTo(ElementTheme.Dark);
            await Assert.That(storage.GetValue("General/Theme", (int)ElementTheme.Default)).IsEqualTo((int)ElementTheme.Dark);
            await Assert.That(receivedMessage).IsNotNull();
            await Assert.That(receivedMessage!.NewValue).IsEqualTo(ElementTheme.Dark);
            await Assert.That(receivedDomainMessage).IsNotNull();
            await Assert.That(receivedDomainMessage!.NewValue).IsEqualTo(ElementTheme.Dark);
            await Assert.That(receivedDomainMessage!.PropertyName).IsEqualTo(nameof(GeneralSettingsContext.Theme));
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task SettingChangedMessage_RoutesExclusivelyToMatchingContextDomain()
    {
        var storage = new MemorySettingsStorage();
        var playerContext = new PlayerSettingsContext(storage);
        var generalContext = new GeneralSettingsContext(storage);

        int playerCount = 0;
        object recipient = new();
        WeakReferenceMessenger.Default.Register<SettingChangedMessage<PlayerSettingsContext, bool>>(
            recipient,
            (r, m) => playerCount++);

        try
        {
            generalContext.ShowRecent = false;
            await Assert.That(playerCount).IsEqualTo(0);

            playerContext.AdvancedMode = true;
            await Assert.That(playerCount).IsEqualTo(1);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    [Test]
    public async Task PlaybackSettingsContext_WhenPositionTrackingChanged_UpdatesStorage()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlaybackSettingsContext(storage);

        context.PersistPlaybackPosition = false;
        context.RestorePlaybackPosition = true;

        await Assert.That(context.PersistPlaybackPosition).IsFalse();
        await Assert.That(context.RestorePlaybackPosition).IsTrue();
        await Assert.That(storage.GetValue("Privacy/PersistPlaybackPosition", true)).IsFalse();
        await Assert.That(storage.GetValue("General/RestorePlaybackPosition", false)).IsTrue();
    }

    [Test]
    public async Task PlayerSettingsContext_GlobalArguments_PersistsValue()
    {
        var storage = new MemorySettingsStorage();
        var context = new PlayerSettingsContext(storage);

        context.GlobalArguments = "-v --network-caching=1000";

        await Assert.That(context.GlobalArguments).IsEqualTo("-v --network-caching=1000");
        await Assert.That(storage.GetValue("Values/GlobalArguments", string.Empty)).IsEqualTo("-v --network-caching=1000");
    }

    private sealed partial class DummySettingsContext : SettingsContextBase<DummySettingsContext>
    {
        public DummySettingsContext(ISettingsStorage storage) : base(storage)
        {
        }

        public double Scale
        {
            get => Get("Dummy/Scale", 1.0);
            set => Set("Dummy/Scale", value);
        }
    }

    [Test]
    public async Task SettingsContextBase_DoubleOverload_PersistsAndNotifies()
    {
        var storage = new MemorySettingsStorage();
        var context = new DummySettingsContext(storage);

        context.Scale = 1.5;

        await Assert.That(context.Scale).IsEqualTo(1.5);
        await Assert.That(storage.GetValue("Dummy/Scale", 0.0)).IsEqualTo(1.5);
    }
}
