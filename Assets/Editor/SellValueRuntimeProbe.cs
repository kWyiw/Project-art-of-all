using System;
using System.Linq;
using System.Reflection;
using ProjectArtOfAll.Board;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Flow;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// Real Play Mode regression: selling is a free action, so it can happen while
    /// a CPU is the current player. The core and the visible local-player G value
    /// must both increase by the sold card's current value.
    /// </summary>
    [InitializeOnLoad]
    public static class SellValueRuntimeProbe
    {
        private const string Map2Path = "Assets/Scenes/Map2.unity";
        private const string RunKey = "Paoa.SellValueRuntimeProbe.Run";
        private const string PreviousDeveloperModeKey =
            "Paoa.SellValueRuntimeProbe.PreviousDeveloperMode";
        private const string PreviousAutoQualityKey =
            "Paoa.SellValueRuntimeProbe.PreviousAutoQuality";
        private static readonly double TimeoutSeconds = 20d;
        private static double startedAt;
        private static double nextActionAt;
        private static int stage;
        private static int shardsBefore;
        private static int expectedRefund;
        private static bool previousDeveloperMode;
        private static bool previousAutoQuality;

        static SellValueRuntimeProbe()
        {
            if (!SessionState.GetBool(RunKey, false))
            {
                return;
            }

            previousDeveloperMode =
                SessionState.GetBool(PreviousDeveloperModeKey, false);
            previousAutoQuality =
                SessionState.GetBool(PreviousAutoQualityKey, true);
            stage = 0;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            EditorSceneManager.OpenScene(Map2Path, OpenSceneMode.Single);
            previousDeveloperMode = GameSettings.DeveloperMode;
            previousAutoQuality = GameSettings.AutoQuality;
            SessionState.SetBool(RunKey, true);
            SessionState.SetBool(PreviousDeveloperModeKey, previousDeveloperMode);
            SessionState.SetBool(PreviousAutoQualityKey, previousAutoQuality);
            GameSession.Reset();
            GameSession.SelectedMapId = MapCatalog.SweetRingId;
            GameSettings.DeveloperMode = true;
            GameSettings.AutoQuality = false;

            stage = 0;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode || stage != 0)
            {
                return;
            }

            stage = 1;
            nextActionAt = EditorApplication.timeSinceStartup + 1d;
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (stage == 0 && EditorApplication.isPlaying)
            {
                stage = 1;
                nextActionAt = now + 1d;
                return;
            }

            if (now - startedAt > TimeoutSeconds)
            {
                Finish(false, "timed out waiting for the sale probe");
                return;
            }

            if (stage == 1 && now >= nextActionAt)
            {
                BoardGameplayController gameplay =
                    UnityEngine.Object.FindObjectOfType<BoardGameplayController>();
                if (gameplay == null || gameplay.HumanPlayer == null)
                {
                    return;
                }

                MatchController match = ResolveMatch(gameplay);
                typeof(MatchState).GetProperty("CurrentPlayerIndex")
                    .SetValue(match.State, 1);
                gameplay.SetDeveloperPlayerStats(0, shards: 10);
                gameplay.GrantDeveloperCard("crowbar");
                CardInstance card = gameplay.HumanPlayer.OwnedCards
                    .FirstOrDefault(item =>
                        string.Equals(
                            item.Definition.BaseId,
                            "crowbar",
                            StringComparison.Ordinal));
                if (card == null)
                {
                    Finish(false, "probe card was not granted");
                    return;
                }

                card.ModifyValue(5);
                shardsBefore = gameplay.HumanPlayer.Shards;
                expectedRefund = gameplay.HumanPlayer.SaleValue(card);
                gameplay.SubmitSellCard(card.Uid);
                stage = 2;
                nextActionAt = now + 0.4d;
                return;
            }

            if (stage != 2 || now < nextActionAt)
            {
                return;
            }

            BoardGameplayController board =
                UnityEngine.Object.FindObjectOfType<BoardGameplayController>();
            TopLeftPlayerCardView localCard =
                UnityEngine.Object.FindObjectOfType<TopLeftPlayerCardView>();
            if (board == null || board.HumanPlayer == null || localCard == null)
            {
                Finish(false, "sale probe could not read the HUD");
                return;
            }

            int coreDelta = board.HumanPlayer.Shards - shardsBefore;
            int displayedShards = localCard.DisplayedShards;
            Debug.Log(string.Concat(
                "[sell-runtime] expected=",
                expectedRefund.ToString(),
                " coreDelta=",
                coreDelta.ToString(),
                " humanShards=",
                board.HumanPlayer.Shards.ToString(),
                " displayedPlayer=",
                (localCard.DisplayedPlayerId + 1).ToString(),
                " displayedShards=",
                displayedShards.ToString()));

            Finish(
                coreDelta == expectedRefund &&
                localCard.DisplayedPlayerId == board.HumanPlayer.Id &&
                displayedShards == board.HumanPlayer.Shards,
                "local visible shards did not update to the seller's value");
        }

        private static MatchController ResolveMatch(BoardGameplayController gameplay)
        {
            FieldInfo field = typeof(BoardGameplayController).GetField(
                "match",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MatchController match = field?.GetValue(gameplay) as MatchController;
            if (match == null)
            {
                throw new InvalidOperationException(
                    "SellValueRuntimeProbe could not resolve MatchController.");
            }

            return match;
        }

        private static void Finish(bool passed, string failure)
        {
            if (stage >= 10)
            {
                return;
            }

            stage = 10;
            SessionState.EraseBool(RunKey);
            SessionState.EraseBool(PreviousDeveloperModeKey);
            SessionState.EraseBool(PreviousAutoQualityKey);
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            GameSettings.DeveloperMode = previousDeveloperMode;
            GameSettings.AutoQuality = previousAutoQuality;
            if (!passed)
            {
                Debug.LogError("[sell-runtime] " + failure);
            }
            else
            {
                Debug.Log("[sell-runtime] complete");
            }

            EditorApplication.isPlaying = false;
            EditorApplication.Exit(passed ? 0 : 1);
        }
    }
}
