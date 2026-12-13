// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class DraftProfileTests
{
    private static readonly System.Collections.Generic.IReadOnlyList<DraftProfile> _profiles =
        DraftProfiles.Build(maxSessions: 1, initialMaxStreams: 100, initialMaxData: 1 << 20);

    [Test]
    [Arguments("draft02", Http3.SETTINGS_ENABLE_WEB_TRANSPORT_DRAFT02)]
    [Arguments("draft07", Http3.SETTINGS_WEB_TRANSPORT_MAX_SESSIONS_DRAFT07)]
    [Arguments("draft13", Http3.SETTINGS_WT_MAX_SESSIONS_DRAFT13)]
    [Arguments("draft15", Http3.SETTINGS_WT_ENABLED_DRAFT15)]
    [Arguments("draft17", Http3.SETTINGS_WT_ENABLED_DRAFT17)]
    public async Task EachSingleDraftProfileAdvertisesItsOwnCodepointAndNoOtherDraftsCodepoint(
        string name,
        long ownCodepoint
    )
    {
        long[] draftCodepoints =
        [
            Http3.SETTINGS_ENABLE_WEB_TRANSPORT_DRAFT02,
            Http3.SETTINGS_WEB_TRANSPORT_MAX_SESSIONS_DRAFT07,
            Http3.SETTINGS_WT_MAX_SESSIONS_DRAFT13,
            Http3.SETTINGS_WT_ENABLED_DRAFT15,
            Http3.SETTINGS_WT_ENABLED_DRAFT17,
        ];
        var ids = _profiles.Single(p => p.Name == name).Settings.Select(s => s.Id).ToArray();

        await Assert.That(ids).Contains(ownCodepoint);
        await Assert
            .That(ids.Intersect(draftCodepoints.Where(c => c != ownCodepoint)).Any())
            .IsFalse();
    }

    [Test]
    public async Task NoProfileSendsTheSameSettingTwiceOnceTheBaseIsAdded()
    {
        foreach (var profile in _profiles)
        {
            var ids = DraftProfiles.Base.Concat(profile.Settings).Select(s => s.Id).ToArray();

            await Assert.That(ids.Distinct().Count()).IsEqualTo(ids.Length);
        }
    }

    [Test]
    public async Task TheAllProfileCarriesEveryDraftCodepointAndBothDatagramCodepoints()
    {
        var ids = _profiles.Single(p => p.Name == "all").Settings.Select(s => s.Id).ToArray();

        await Assert.That(ids).Contains(Http3.SETTINGS_ENABLE_WEB_TRANSPORT_DRAFT02);
        await Assert.That(ids).Contains(Http3.SETTINGS_WEB_TRANSPORT_MAX_SESSIONS_DRAFT07);
        await Assert.That(ids).Contains(Http3.SETTINGS_WT_MAX_SESSIONS_DRAFT13);
        await Assert.That(ids).Contains(Http3.SETTINGS_WT_ENABLED_DRAFT15);
        await Assert.That(ids).Contains(Http3.SETTINGS_WT_ENABLED_DRAFT17);
        await Assert.That(ids).Contains(Http3.SETTINGS_H3_DATAGRAM);
        await Assert.That(ids).Contains(Http3.SETTINGS_H3_DATAGRAM_DRAFT);
    }

    [Test]
    public async Task TheNoneProfileAdvertisesNothingBeyondTheBase()
    {
        await Assert.That(_profiles.Single(p => p.Name == "none").Settings.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ParsesACustomSettingsList()
    {
        var settings = DraftProfiles.ParseSettingsList("0x2b603742=1, 51=1,0x14e9cd29=100");

        await Assert.That(settings.Count).IsEqualTo(3);
        await Assert.That(settings[0]).IsEqualTo(new Setting(0x2b603742, 1));
        await Assert.That(settings[1]).IsEqualTo(new Setting(51, 1));
        await Assert.That(settings[2]).IsEqualTo(new Setting(0x14e9cd29, 100));
    }

    [Test]
    public async Task RefusesACustomSettingWithoutAValue()
    {
        await Assert
            .That(() => DraftProfiles.ParseSettingsList("0x2b603742"))
            .Throws<System.FormatException>();
    }
}
