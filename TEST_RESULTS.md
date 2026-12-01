# Latest verification — 30 November 2026, with nutrient cycle, contagious disease & outbreak tool, inherited boldness gene, and standalone desktop build (items 17, 25, 50)

**391 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261130T144508402284Z/results.xml)), with `SpeciesSplitCalibrationTests` splitting the first species after a median of **56 generations** (runs 33 to 78, squarely inside the 40–75 target band).

- `EcologyAndPersonalityTests.CarcassConsumptionAndDecayFertiliseNearbySoil` (Play Mode): verifies consumed carcasses return `CarcassMealNutrientShare` (`35%`) of their raw nutrition to soil within `fertilityRadius`, completely rotted carcasses return `100%`, soil outside `fertilityRadius` stays unfertilised, and teardown removal does not emit phantom nutrients.
- `EcologyAndPersonalityTests.DiseaseTransmissionChanceIsInvariantAcrossOneXAndFiftyXStepSizes` and `ContagiousOutbreakHitsCrowdedHerdHarderStopsBreedingAndPreservesEnergyLedger` (Edit Mode + Play Mode): verifies `1 - exp(-hazard * dt)` transmission is invariant between `1×` (`0.02 s`) and `50×` (`0.5 s`) steps, crowded herds suffer large outbreaks while scattered animals outside `diseaseContactRadius` do not, infected animals pay higher upkeep and stop breeding, recovered animals gain temporary immunity, and `EnergyLedger` remains at zero violations and zero gap.
- `GodToolsTests.ParsesEveryKindWithItsDefaults`: now also verifies `disease@750` and `outbreak@900:45x6` intervention parsing.
- `EcologyAndPersonalityTests.BoldnessGeneShapesWanderFleeFightForagingAndHuntingDecisions` and `DesktopBuildResolvesEnabledMainTerrainScene`: verifies `AnimalGene.Boldness` (`[0, 1]`, recorded in `TraitCharts.OtherGenes` and `lives.csv`/`traits.csv` schema 14) leaves `0.5` founders at exact `1×` baseline multipliers, separates bold vs cautious fight/flee, foraging-under-distant-passive-threat, hunt injury-risk, and wander/flee ranges, and resolves `Assets/_Max/Scenes/Terrain.unity` for standalone macOS builds.

# 28 November 2026, with Grubby neck/head eyes, distinct daughter species colours, and pause menu merge (item 33)

**386 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261128T133746420792Z/results.xml)), after merging `origin/main` (`4785e9e4`, splash screen and pause/quit menu) and aligning `TraitChartsView.OnGUI` with `PauseMenu.CoversScreen`.

- `SpeciesSplitsTests.DaughterSpeciesColorsStayDistinctFromParentAndLivingSpecies`: verifies `SpeciesManager.GenerateDaughterColor(parentColor, livingColors)` shifts daughter hues by at least `0.18` (`65°+`), keeps vibrant saturation and readable brightness, and steers away from all currently living species colours.
- `AnimalBehaviourPlayModeTests.GrubbysRigCarriesThePartsAndLeavesABodyWhenItDies`: now also verifies that a full-grown `Neck` on Grubby stretches more than twice the body length above its underside, builds 5 submeshes on `socket_head` (`Body`, `Mouth`, `Teeth`, `EyeWhite`, `Pupil`), shuts Grubby's lower jaw via `GrubbyMouth`, and lifts nocturnal `Eyeshine` up onto the neck head's pupils.

# 27 November 2026, with tides, intertidal food, and tsunamis (item 77)

**385 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261127T113836850539Z/results.xml)), with zero new shader errors or warnings.

- `DayCycleTests.SpringAndNeapTidesFollowTheMoonAndCrossMidnightWithoutAJump` and `SeaMaskMovesTheSeaAndCoastWhileLeavingRiversAndLakesStill`: verifies ±0.5 m spring tides at new/full moon and ±0.2 m neap tides at the quarters, smooth daily continuity across midnight, and that `FreshWater.SeaMask` isolates the sea and low sea-coast from inland lakes, lake banks and rivers.
- `WaterAccessTests.LowShoreAndTidalFlatTrianglesHaveTheirOwnAreas` and `TideFlipsLowShoreAndTidalFlatAccessAndTsunamiClosesThemToWaders`: verifies `LowShore` (area 8) and `TidalFlat` (area 9) triangle classification, dynamic walkability/wading hysteresis without NavMesh rebuilds, and tsunami surge closure to non-swimmers while keeping fresh water open.
- `SeaFoodTests.TidalFlatsGrowBothSeaweedAndMusselsAndLooksBuildCleanly`: verifies intertidal bladderwrack `Seaweed` (`FoodType.Plant`) and `Mussels` (`FoodType.Meat`) yields, substrate selection, and procedural meshes in `SeaPlantLooks.DressTidal`.
- `GodToolsTests.ParsesEveryKindWithItsDefaults` and `ParsesDurationAndAmount`: verifies `tsunami@1000` / `tsunami@500:45x9` parsing and `GodTools.TsunamiSurgeAt` drawback-then-crest profile.
- `TidePlayModeTests` (2 Play Mode tests): `LandAnimalsForageTidalFlatMusselsAndSeaweedAtLowTideWithoutNavMeshRebuild` verifies a non-swimmer is blocked from submerged tidal-flat food during a high surge and walks dry-footed across the exposed tidal flat at low tide to eat seaweed/mussels without rebuilding the NavMesh; `ATsunamiRaisesTheSeaDrownsTrappedCoastalNonSwimmersSparesHighGroundAndSwimmersAndIsRecorded` verifies tsunami drawback and crest, drowning of trapped low-coast non-swimmers, survival of high-ground animals and swimmers, and `tsunami` / `tsunami-end` event logging.

# Earlier on 27 November 2026, with item 30 completed (player-build revision stamping and in-game trait charts)

**378 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261127T095112736988Z/results.xml)).

- `RunRecordingTests.PlayerBuildsFallBackToEmbeddedBuildRevisionWhileExplicitAndEditorTakePrecedence`: verifies explicit > Editor Git > embedded `BuildRevision` resource fallback (`RunRevisionStamp` `IPreprocessBuildWithReport`/`IPostprocessBuildWithReport`) and cleanup.
- `TraitChartsTests` (3 Edit Mode tests): neutral drift band scaling across proportional and additive genes with limit clamping, bimodal histogram binning + limit shares + harmful-load/perk shares, and baseline-preserving decimation with extinct-species retention.
- `TraitChartsPlayModeTests.TheViewSamplesInheritedGenesIgnoresSeasonalEffectsAndPaintsEveryTab`: verifies `TraitChartsView` samples inherited genomes unaffected by winter movement slowdown, flags `Torpor` at its minimum, and renders all three tabs (`Headline`, `OtherGenes`, `LoadAndPerks`) to PNG + summary text.

# Earlier on 27 November 2026, threshold 0.045, pursuit stall fix and Grubby rig glow/eyeshine (items 14, 33, 66, 75, 76)

**373 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261127T093226969327Z/results.xml)), with no shader errors or warnings.

- `SpeciesSplitCalibrationTests`: at `DefaultSpeciationThreshold = 0.045` (also applied to `Terrain.unity`), median first split is **59.5 generations** (runs 26 to 84), back inside the 50–60 target band from 65.5–71.
- `MeatLeaningAnimalsHuntTheirOwnKind` (and `SeekingMate` pursuit): `UpdatePathToMovingTarget` now refreshes the path when `NavMeshAgent` halts at `stoppingDistance` with `hasPath` still true while the moving target slipped outside `CurrentAttackRange` by less than `preyPathTargetMovementThreshold` (5 m), eliminating the 10 s unproductive-hunt stall.
- `GrubbysRigCarriesThePartsAndLeavesABodyWhenItDies`: now also verifies that animated Grubby mounts `Eyeshine` on `socket_head` (and lifts it onto `EyeStalks` pupils when grown), skins `Glow` to the rig on `skinSubmesh` only (never teeth/mouth/tongue), hides `Glow` when the perk is lost, and disables both on `Grubby Corpse`.

# 18 November 2026, with Grubby's crawl and actions fixed (item 33)

**373 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261118T071413184126Z/results.xml)). New: `AnimalBehaviourPlayModeTests.GrubbysCrawlDoesNotStutterAtHighSpeed` (six Grubbies at 10× for ten real seconds; no crawl may stop within 0.4 s). Run against the code before the fix it failed with 27 of 49 crawls stopping within 0.4 s.

# 18 November 2026, with Grubby's mouth closing behind a neck (item 33)

**372 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261118T055724282537Z/results.xml)). `GrubbysRigCarriesThePartsAndLeavesABodyWhenItDies` now also checks that a full-grown neck shuts Grubby's own mouth (the jaw within 1° of shut) and that an animal without a neck keeps it open.

# 17 November 2026, with Grubby's six clips (item 33)

**372 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261117T161239663168Z/results.xml)), with every Play Mode animal drawn by Grubby's animated rig. New: `AnimalBehaviourPlayModeTests.GrubbysRigCarriesThePartsAndLeavesABodyWhenItDies`. The run before it had 371 of 372: `BodyPartsAreBuiltFromTheGenome` looked for the merged parts mesh, which an animated animal no longer has (its parts are on the socket bones); its helper now looks on the rig.

# 17 November 2026, with Grubby and the modelled body parts (item 33)

**371 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261117T141903187154Z/results.xml)), with every Play Mode animal drawn as Grubby (the look asset loads from Resources), and item 64 in the working tree. No new tests: the look changes no rule.

# 15 November 2026, with species splits that stick (item 64)

**370 passed, 1 failed, 0 skipped** of 371 in Unity 6000.4.1f1, twice ([first](Logs/TestResults/20261115T064201993402Z/results.xml), [second](Logs/TestResults/20261115T073139789213Z/results.xml)). The first failure was `MeatLeaningAnimalsHuntTheirOwnKind` (fails now and then since item 60; passed four times alone). The second was `AGlowingPartnerIsNoticedFromTwiceAsFarAtNight` ("did not find the glowing partner"), which passed in every earlier full run and six times alone: its 25 s wait was too short under load and is now 60 s. Not re-run in full since. New: six Edit Mode tests in `SpeciesSplitsTests` and the Play Mode `AGroupBecomesASpeciesOnlyAfterStayingApartAndMergesBackWhenClose`.

# 14 November 2026, with the snowball fertility curve and hybrid births (item 63)

**364 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261114T055712699586Z/results.xml)). New: `MatingRulesTests.SnowballFertilityFallsEverFasterToNoneAtTheThreshold` and `HybridsComeFromParentsMoreThanHalfTheThresholdApart`, the Play Mode `DistantPairsHaveYoungThatCountAsHybrids`, and a `parent_distance` check in `RunRecordingTests`.

# 14 November 2026, with SeekFood split into partial files

**361 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261114T054400655085Z/results.xml)) after `SeekFood` was split into ten partial-class files with no code changed. `MeatLeaningAnimalsHuntTheirOwnKind`, which failed in the run before, passed. No new compiler warnings.

# 14 November 2026, with plankton at night and the glow perk (item 76)

**360 passed, 1 failed, 0 skipped** of 361 in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261114T045404132772Z/results.xml)), on a working tree that also held items 67 and 59 (not committed). The failure was `MeatLeaningAnimalsHuntTheirOwnKind` ("did not kill its own kind within 30 s"), which has failed now and then since item 60; run alone afterwards it passed three times out of three. New: `AnimalPerksTests.GlowCostsEnergyAndIsNoticedFurtherInTheDark`, `SeaFoodTests.PlanktonAreRichAtNightAndPoorByDay` and `OnlyPlanktonFoodFollowsTheTimeOfDay`, and the Play Mode `AGlowingPartnerIsNoticedFromTwiceAsFarAtNight`. `SpeciesSplitCalibrationTests` passes with a median first split of 65.5 generations (runs 43 to 96).

# 14 November 2026, with the replay without selection (item 59)

**357 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261114T043451407722Z/results.xml)), on a working tree that also held item 67 (not committed). New: `NeutralReplayTests` (three Edit Mode tests, one of them run for both replay modes). `python3 Tools/neutral_replay.py --self-test` passes seven checks on the same kind of made-up records outside Unity. A first full run, before the family-tree mode, had 356 of 356.

# 14 November 2026, with family lines (item 65)

**353 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T193928177706Z/results.xml)), on a working tree that also held item 67 (not committed). New: five Edit Mode tests in `FamilyLinesTests` and `FamilyLinesPlayModeTests.TheViewRecordsBirthsAndDeathsAndBuildsAFounderLineEach`; `Tools/muller_plot.py --self-test` passes on the same made-up family. The first full run had 352 of 353: the new Play Mode test redrew the chart before a simulated second had passed (the founder clones within its first frames) and the view skipped redraws under 1 s; the view now draws from any time above 0, the test waits 2 s, and the six family line tests then passed on their own ([NUnit XML](Logs/TestResults/20261113T193855304370Z/results.xml)) before this full run.

# 14 November 2026, with natural events and wildfire (items 78 and 79)

**347 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T190355529596Z/results.xml)), with the final wildfire settings and the fire visuals (the fire map hooks in the Terrain, Vegetation and GrassField shaders, and the flame, spark and smoke particles); also 347 of 347 before the visuals ([NUnit XML](Logs/TestResults/20261113T182232492054Z/results.xml)). The visuals soaks' logs had no shader errors. Both runs were on a working tree that also held item 67 (body size scaling, not committed at the time), whose `BiggerBodiesStoreMoreAndLastLongerBetweenMeals` is one of the 347. New: 13 Edit Mode tests in `WildfireTests` (fire spreads through fuel and burns out; a river and bare rock stop it; snow and wet ground don't carry it; fuel follows trees, grass and rock; fire runs further downwind and uphill; the same seed burns the same cells; heat is felt in and beside the flames and smoke drifts downwind; putting a fire out; dryness peaks in late summer and stays up into fall; fire danger; god tool parsing; compass points) and 3 Play Mode tests in `WildfirePlayModeTests` (an animal near a fire runs from it; a trapped animal dies of fire, counted by the Species Manager and against its fire; a fire burns out, burns the plants inside it and not outside, and its start and end are recorded).

The first full run, before the tuning, had 345 of 347: `SeasonTests.ASeasonSummaryReportsWhatHappenedDuringTheSeason` expected the season line without the new `fire 0`, and `AnAnimalCaughtInTheFlamesDiesOfFire` lost its death callback across the domain reload when entering Play Mode (the callback is now made after it, as the other Play Mode tests do). Both fixed; the 13 Edit Mode tests were also run outside Unity after each tuning change.

# 13 November 2026, with body size scaling (item 67)

**331 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T164654069141Z/results.xml)). New: `BiggerBodiesStoreMoreAndLastLongerBetweenMeals`. The calibration test is unaffected (item 67 adds no gene).

# 13 November 2026, with ageing (item 68)

**330 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T151331352848Z/results.xml)). New: `AgeingAnimalsWeakenSlowDownAndDieBeforeTheirLifespan`. `SpeciesSplitCalibrationTests` passes with a median first split of 71 generations, near the top of its 40 to 75 band; a threshold of 0.045 would give 54.5.

# 13 November 2026, with perks easier to lose than to gain (item 62)

**329 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T133026425931Z/results.xml)). New: `PerksAreGainedAndLostAtTheirOwnChances`. `SpeciesSplitCalibrationTests` passes with a median first split of 66.5 generations (was about 51.5), inside its 40 to 75 band.

# 13 November 2026, with the carcass rules fixed (item 61)

**328 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T082017918454Z/results.xml)). New: `ACarcassHoldsNoMoreThanTheBodyCostAndTheStore`. Its first run failed because the dying animal ate its own carcass before it was removed, which the test loop allows and the game loop does not; a dying animal can no longer eat. The hunting and scavenging tests pass with the leaner carcasses.

# 13 November 2026, with the energy ledger (item 61)

**327 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T081125841990Z/results.xml)). Two new Play Mode tests: `TheEnergyLedgerBalancesThroughEatingALitterGrowthAndADeath` (also passed three times on its own) and `HarmfulMutationsRaiseUpkeepByTheirFullCost`. `MeatLeaningAnimalsHuntTheirOwnKind`, which failed once in the run before, passed here; it has not been changed.

# 13 November 2026, with the sexual-drive lock (item 60)

**324 passed, 1 failed, 0 skipped** of 325 in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T074614389119Z/results.xml)). The new `ALockedSexualDriveHoldsInTheChildrenWhateverTheyInherit` passed, and three times on its own. The failure was `MeatLeaningAnimalsHuntTheirOwnKind` ("did not kill its own kind within 30 s"), which the lock does not touch (it is off by default). Run alone six times afterwards, it passed five times and one run reported no result, so it looks like a third test that depends on chance: the chase has to succeed inside 30 s. Not fixed.

# 13 November 2026, after the test fixes

**324 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 ([NUnit XML](Logs/TestResults/20261113T070910670535Z/results.xml)), with two tests that failed now and then made independent of chance. Each then passed eight times in a row on its own. Only test code changed.

- `NewbornsStartSmallAndGrowToFullSizeByMaturity` compares a clone with its parent, but children mutate (5% per gene, up to 10% of the value), so a mutation in vision, body size or a body part sometimes pushed a comparison past its tolerance. The test now turns mutation off for that parent.
- `NightEyesFindFoodOnAMoonlessNight` left the ordinary-eyed animal free to wander 20 m at a time, so it could walk within its 16.5 m of night sight of a plant 25 m away. It now stays where it is.

# Earlier on 13 November 2026

**322 passed, 2 failed, 0 skipped** of 324 in Unity 6000.4.1f1 with life records (item 57) ([NUnit XML](Logs/TestResults/20261113T064931125928Z/results.xml)). The suite has not been re-run in full since.

- `EveryAnimalLeavesOneLifeRecordThatNamesItsParent` (new) failed because it expected the origin `founder` for an animal the test helper places the way off-screen arrivals come back; the expectation was corrected to `offscreen`. It then passed, as did `RunRecordingTests` (5) and `RunRecorderLifecycleTests` (4) run on their own.
- `NightEyesFindFoodOnAMoonlessNight` failed with "the animal with ordinary eyes found food it should not see". Run alone three times it passed twice and failed once, so it fails now and then. The likely cause, not confirmed: the ordinary-eyed animal wanders up to 20 m and its plant is 25 m away, so it can come within its 16.5 m night sight. Item 57 does not touch seeing or wandering.

# 10 November 2026

**321 passed, 1 failed, 0 skipped** of 322 in Unity 6000.4.1f1 with generations recorded (item 54) ([NUnit XML](Logs/TestResults/20261110T085806513443Z/results.xml)). Two tests cover the item: `GeneLimitsCountAnimalsAtEitherEndOfAGenesRange`, and the recorder's live-animal test now checks the generation and gene-limit columns. The failure was `NewbornsStartSmallAndGrowToFullSizeByMaturity`: a child's vision read 110.55 against 110 ± 0.5. It passed twice when run alone afterwards, so it looks like an occasional failure, possibly a vision mutation in the child; the cause is not confirmed.

# 1 November 2026, third round

**279 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 after thirst (item 27) ([NUnit XML](Logs/TestResults/20261101T165334883659Z/results.xml)). Two new Play Mode tests: a thirsty animal walks to water and drinks until nearly full; an animal with no water dies of thirst. The first run caught animals stopping their drink at the thirst threshold, now fixed.

# Second round, 1 November 2026

**277 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 after the founder start, the cold cost, the 5% mutation cost, the inspector, the species tree and the god tools ([NUnit XML](Logs/TestResults/20261101T160428677684Z/results.xml)). New: `GodToolsTests` for the schedule parser; the off-screen population tests expect the new cold cost.

# Earlier on 1 November 2026

**268 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 after juvenile growth, the litter size gene, the panel chart and the heatmap's season input ([NUnit XML](Logs/TestResults/20261101T151541325480Z/results.xml)). Two new Play Mode tests: a newborn starts at the newborn size fraction, is full-grown at maturity and paid for growing; a litter of three shares the birth energy equally.

# Previous verification — 29 October 2026

**266 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1 after the high-priority backlog follow-up.

- [NUnit XML](Logs/TestResults/20261029T125629673218Z/results.xml)
- [Unity test log](Logs/TestResults/20261029T125629673218Z/editor.log)
- Added vegetation hash distribution/full-seed/stream regressions and actual spruce placement coverage.
- Added continuous breeding-wait episode tests and a live-animal CSV cross-check at 1× and 50×.
- Added automatic-vs-explicit revision label coverage.
- Full Terrain smoke run with maps: corrected soak duration recorded 400.014 s for a 400 s request (41 strictly increasing CSV observations), with recording closed before map capture. Evidence: `Logs/SoakRuns/2026-10-29-priority-review/`.
- The captured tree distribution is scattered; the pre-existing black ground in batch rendering remains unresolved.

The previous verification below is retained as history.

# Unity test results — 28 October 2026

Final run: **257 passed, 0 failed, 0 skipped** in Unity 6000.4.1f1. Tests ran from the command line against a separate project copy with graphics enabled. The original open editor was not controlled or closed.

Run again on 29 October 2026, after the top-down map tool change and before committing to `main`: **257 passed, 0 failed, 0 skipped**, with the same counts per assembly ([NUnit XML](Logs/TestResults/20261029T111602377685Z/results.xml)).

| Test assembly | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Boreal.Animals.Tests.dll | 133 | 0 | 0 |
| Boreal.AnimalTerrainIntegration.Tests.dll | 20 | 0 | 0 |
| Boreal.EcosystemSimulation.Tests.dll | 30 | 0 | 0 |
| Boreal.TerrainGeneration.Tests.dll | 74 | 0 | 0 |

## Fixes and coverage

- Connected the batch editor to the existing local licensing service; no UI automation needed.
- Fixed unreachable-food test state being lost across a Play Mode domain reload by allocating its callback closure in a separate post-reload iterator. Added explicit Play Mode teardown.
- Moved season publication/lifecycle verification into a genuine Play Mode test, including toggling seasons and disabling the clock.
- Enabled graphics for real GPU ocean verification; the final run skips no GPU tests.
- Added recorder tests for pause/resume, world resets, disable/re-enable, exclusive file access after close, and quit-callback finalization.
- A new repeated-paused-reset test exposed a product bug. Added SpeciesManager.WorldRevision and used it to separate recordings and reset seasonal summaries even when simulated time is unchanged.

## Evidence

- [Final NUnit XML](Logs/TestResults/20261028T163050898960Z/results.xml)
- [Final Unity log](Logs/TestResults/20261028T163050898960Z/editor.log)
- [Repeatable command-line runner](Tools/run_unity_tests.py)
- [Testing instructions](TESTING.md)

The XML/log are local ignored outputs. Tests do not establish long-run ecological balance, visual correctness of the complete island, or process-crash durability. The quit test invokes Unity's callback rather than terminating the process.
