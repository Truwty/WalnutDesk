using WalnutDesk.Core.Quality;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// Which graphics level the desk takes when it is left to choose, and what each level costs. This is the desk's way of fitting the computer it runs on (the room is
/// drawn by the processor alone, so a slow computer or a remote desktop session has to be given a plainer room): the levels, the choice, and the order they step down in.
/// </summary>
public class QualityProfileTests
{
    private const long Hd = 1920L * 1080L;
    private const long Uhd = 3840L * 2160L;

    private static readonly QualityMode[] FromRichestToPlainest =
        { QualityMode.Ultra, QualityMode.High, QualityMode.Medium, QualityMode.Low, QualityMode.Compatibility };

    private static int Rank(QualityMode mode) => Array.IndexOf(FromRichestToPlainest, mode);

    [Theory]
    [InlineData(16, 32768L, Hd, false, QualityMode.Ultra)]
    [InlineData(12, 15000L, Uhd, false, QualityMode.Ultra)]
    [InlineData(12, 15000L, Uhd + 1, false, QualityMode.High)]
    [InlineData(16, 32768L, 7680L * 4320L, false, QualityMode.High)]
    [InlineData(11, 32768L, Hd, false, QualityMode.High)]
    [InlineData(12, 14999L, Hd, false, QualityMode.High)]
    [InlineData(8, 16384L, Hd, false, QualityMode.High)]
    [InlineData(5, 6000L, Hd, false, QualityMode.High)]
    [InlineData(8, 5999L, Hd, false, QualityMode.Medium)]
    [InlineData(5, 4096L, Hd, false, QualityMode.Medium)]
    [InlineData(4, 16384L, Hd, false, QualityMode.Medium)]
    [InlineData(3, 8192L, Hd, false, QualityMode.Medium)]
    [InlineData(2, 16384L, Hd, false, QualityMode.Low)]
    [InlineData(1, 8192L, Hd, false, QualityMode.Low)]
    [InlineData(8, 3499L, Hd, false, QualityMode.Low)]
    [InlineData(8, 3500L, Hd, false, QualityMode.Medium)]
    [InlineData(1, 1024L, Hd, false, QualityMode.Low)]
    public void Left_to_choose_the_desk_takes_the_level_the_computer_can_keep_up_with(int processors, long memoryMb, long screenPixels, bool remote, QualityMode expected)
    {
        Assert.Equal(expected, QualityProfile.Choose(processors, memoryMb, screenPixels, remote));
    }

    [Theory]
    [InlineData(1, 1024L)]
    [InlineData(4, 8192L)]
    [InlineData(16, 32768L)]
    [InlineData(64, 262144L)]
    public void A_remote_desktop_session_always_gets_the_plain_level_whatever_the_computer(int processors, long memoryMb)
    {
        Assert.Equal(QualityMode.Compatibility, QualityProfile.Choose(processors, memoryMb, Hd, remoteSession: true));
        Assert.Equal(QualityMode.Compatibility, QualityProfile.Choose(processors, memoryMb, Uhd * 4, remoteSession: true));
    }

    [Fact]
    public void The_plain_level_is_only_ever_reached_on_a_remote_connection_or_by_choice_never_by_a_slow_computer()
    {
        foreach (var processors in new[] { 1, 2, 3, 4, 6, 8, 12, 16, 64 })
            foreach (var memory in new[] { 512L, 2048L, 3499L, 3500L, 5999L, 6000L, 14999L, 15000L, 65536L })
                foreach (var pixels in new[] { 640L * 480L, Hd, Uhd, 7680L * 4320L })
                    Assert.NotEqual(QualityMode.Compatibility, QualityProfile.Choose(processors, memory, pixels, remoteSession: false));
    }

    [Fact]
    public void Choosing_never_gives_Auto_back_and_a_better_computer_never_gets_a_poorer_level()
    {
        var processors = new[] { 1, 2, 3, 4, 5, 8, 11, 12, 16, 64 };
        var memory = new[] { 512L, 3499L, 3500L, 5999L, 6000L, 14999L, 15000L, 65536L };
        foreach (var pixels in new[] { Hd, Uhd })
        {
            foreach (var m in memory)
            {
                var last = -1;
                foreach (var p in processors)
                {
                    var mode = QualityProfile.Choose(p, m, pixels, false);
                    Assert.NotEqual(QualityMode.Auto, mode);
                    Assert.True(last < 0 || Rank(mode) <= last, $"{p} processors and {m} MB gave a poorer level than fewer processors did.");
                    last = Rank(mode);
                }
            }
            foreach (var p in processors)
            {
                var last = -1;
                foreach (var m in memory)
                {
                    var rank = Rank(QualityProfile.Choose(p, m, pixels, false));
                    Assert.True(last < 0 || rank <= last, $"{p} processors and {m} MB gave a poorer level than less memory did.");
                    last = rank;
                }
            }
        }
    }

    [Fact]
    public void A_bigger_screen_never_gets_a_richer_level_than_a_smaller_one()
    {
        foreach (var p in new[] { 4, 8, 12, 16 })
            foreach (var m in new[] { 4096L, 8192L, 16384L, 65536L })
            {
                var small = Rank(QualityProfile.Choose(p, m, 1280L * 720L, false));
                var hd = Rank(QualityProfile.Choose(p, m, Hd, false));
                var uhd = Rank(QualityProfile.Choose(p, m, Uhd, false));
                var huge = Rank(QualityProfile.Choose(p, m, 7680L * 4320L, false));
                Assert.True(small <= hd && hd <= uhd && uhd <= huge, $"{p} processors, {m} MB: {small}, {hd}, {uhd}, {huge}");
            }
    }

    [Fact]
    public void Each_step_down_costs_less_and_never_gives_back_a_feature()
    {
        for (var i = 1; i < FromRichestToPlainest.Length; i++)
        {
            var richer = QualityProfile.For(FromRichestToPlainest[i - 1]);
            var plainer = QualityProfile.For(FromRichestToPlainest[i]);
            var step = $"{richer.Mode} to {plainer.Mode}";
            Assert.True(plainer.RoomScale < richer.RoomScale, "The picture gets smaller: " + step);
            Assert.True(plainer.ShadowSamples <= richer.ShadowSamples, "Fewer shadow samples: " + step);
            Assert.True(plainer.MaxFramesPerSecond <= richer.MaxFramesPerSecond, "No more frames a second: " + step);
            Assert.True(plainer.ShadowBlurRadius <= richer.ShadowBlurRadius, "No wider shadow blur: " + step);
            Assert.True(!plainer.SoftShadows || richer.SoftShadows, "Soft shadows do not come back: " + step);
            Assert.True(!plainer.WoodGrainDetail || richer.WoodGrainDetail, "Grain detail does not come back: " + step);
            Assert.True(!plainer.PaperFibres || richer.PaperFibres, "Paper fibres do not come back: " + step);
            Assert.True(!plainer.Vignette || richer.Vignette, "The vignette does not come back: " + step);
            Assert.True(!plainer.Animations || richer.Animations, "Animation does not come back: " + step);
        }
    }

    [Fact]
    public void The_plain_level_is_plain_flat_painting_with_no_soft_shadows_no_blur_no_vignette_and_no_animation()
    {
        var plain = QualityProfile.For(QualityMode.Compatibility);
        Assert.Equal(QualityMode.Compatibility, plain.Mode);
        Assert.False(plain.SoftShadows);
        Assert.Equal(0, plain.ShadowSamples);
        Assert.Equal(0, plain.ShadowBlurRadius);
        Assert.False(plain.WoodGrainDetail);
        Assert.False(plain.PaperFibres);
        Assert.False(plain.Vignette);
        Assert.False(plain.Animations);
        Assert.True(plain.RoomScale <= QualityProfile.For(QualityMode.Low).RoomScale);
    }

    [Fact]
    public void No_level_asks_for_more_than_sixty_frames_a_second_or_a_picture_bigger_than_the_screen()
    {
        foreach (var mode in FromRichestToPlainest)
        {
            var profile = QualityProfile.For(mode);
            Assert.True(profile.MaxFramesPerSecond is >= 1 and <= 60, $"{mode}: {profile.MaxFramesPerSecond} frames a second");
            Assert.True(profile.RoomScale > 0f && profile.RoomScale <= 1f, $"{mode}: scale {profile.RoomScale}");
        }
    }

    [Fact]
    public void Each_level_is_what_it_says_and_the_levels_differ()
    {
        foreach (var mode in FromRichestToPlainest) Assert.Equal(mode, QualityProfile.For(mode).Mode);
        Assert.Equal(FromRichestToPlainest.Length, FromRichestToPlainest.Select(QualityProfile.For).Distinct().Count());
    }

    [Fact]
    public void Auto_is_not_a_level_of_its_own_it_becomes_one_when_it_is_resolved_for_a_computer()
    {
        var auto = QualityProfile.For(QualityMode.Auto);
        Assert.Equal(QualityMode.Auto, auto.Mode);

        var resolved = auto.Resolve(logicalProcessors: 8, totalMemoryMb: 16384L, largestScreenPixels: Hd, remoteSession: false);
        Assert.Equal(QualityProfile.For(QualityMode.High), resolved);

        var remote = auto.Resolve(8, 16384L, Hd, remoteSession: true);
        Assert.Equal(QualityProfile.For(QualityMode.Compatibility), remote);

        var small = auto.Resolve(2, 2048L, Hd, remoteSession: false);
        Assert.Equal(QualityProfile.For(QualityMode.Low), small);
    }

    [Fact]
    public void A_level_that_was_chosen_is_never_changed_by_what_the_computer_is_like()
    {
        var chosen = QualityProfile.For(QualityMode.Ultra);
        Assert.Same(chosen, chosen.Resolve(1, 1024L, Hd, remoteSession: true));
        Assert.Equal(QualityMode.Ultra, chosen.Resolve(2, 2048L, Uhd * 4, remoteSession: true).Mode);
    }
}
