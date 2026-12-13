using System;
using DualSenseClient.GUI.Services;

namespace DualSenseClient.Tests.GUI.Services;

/// <summary>
/// Tests for the weekly donate prompt gating: the support dialog may be shown
/// automatically only when enabled and at least seven days have passed since
/// it was last shown automatically.
/// </summary>
[TestFixture]
public sealed class DonatePromptPolicyTests
{
    private static readonly DateOnly Today = new DateOnly(2026, 12, 13);

    [Test]
    public void IsDue_Disabled_ReturnsFalse() => Assert.That(DonatePromptPolicy.IsDue(false, Today.AddDays(-30), Today), Is.False);

    [Test]
    public void IsDue_NeverShown_ReturnsFalse() => Assert.That(DonatePromptPolicy.IsDue(true, default, Today), Is.False);

    [Test]
    public void IsDue_SixDaysAgo_ReturnsFalse() => Assert.That(DonatePromptPolicy.IsDue(true, Today.AddDays(-6), Today), Is.False);

    [Test]
    public void IsDue_ExactlySevenDaysAgo_ReturnsTrue() => Assert.That(DonatePromptPolicy.IsDue(true, Today.AddDays(-7), Today), Is.True);

    [Test]
    public void IsDue_ThirtyDaysAgo_ReturnsTrue() => Assert.That(DonatePromptPolicy.IsDue(true, Today.AddDays(-30), Today), Is.True);

    [Test]
    public void IsDue_FutureStamp_ReturnsFalse() => Assert.That(DonatePromptPolicy.IsDue(true, Today.AddDays(3), Today), Is.False);

    [Test]
    public void Decide_DeferredByWhatsNew_Defers() =>
        Assert.That(DonatePromptPolicy.Decide(true, true, Today.AddDays(-30), Today, false), Is.EqualTo(DonatePromptAction.Defer));

    [Test]
    public void Decide_Disabled_Defers() =>
        Assert.That(DonatePromptPolicy.Decide(false, false, Today.AddDays(-30), Today, false), Is.EqualTo(DonatePromptAction.Defer));

    [Test]
    public void Decide_NeverShown_SilentStamps() =>
        Assert.That(DonatePromptPolicy.Decide(false, true, default, Today, false), Is.EqualTo(DonatePromptAction.SilentStamp));

    [Test]
    public void Decide_NeverShownWhileTrayHidden_SilentStamps()
    {
        // The silent first-run stamp precedes the tray guard (spec ordering):
        // starting the weekly clock while hidden delays the first popup, never nags.
        Assert.That(DonatePromptPolicy.Decide(false, true, default, Today, true), Is.EqualTo(DonatePromptAction.SilentStamp));
    }

    [Test]
    public void Decide_DueWhileTrayHidden_Defers() =>
        Assert.That(DonatePromptPolicy.Decide(false, true, Today.AddDays(-30), Today, true), Is.EqualTo(DonatePromptAction.Defer));

    [Test]
    public void Decide_DueAndVisible_Shows() =>
        Assert.That(DonatePromptPolicy.Decide(false, true, Today.AddDays(-7), Today, false), Is.EqualTo(DonatePromptAction.Show));

    [Test]
    public void Decide_NotDue_Defers() =>
        Assert.That(DonatePromptPolicy.Decide(false, true, Today.AddDays(-6), Today, false), Is.EqualTo(DonatePromptAction.Defer));

    [Test]
    public void Decide_FutureStamp_Defers() =>
        Assert.That(DonatePromptPolicy.Decide(false, true, Today.AddDays(3), Today, false), Is.EqualTo(DonatePromptAction.Defer));
}