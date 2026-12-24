namespace BeyondTheSurface
{
    /// <summary>
    /// What the player did in each scenario during this run, kept across scene loads (static, in memory)
    /// so the Retrospective room can tell it back at the end. Names live in GameManager (PlayerPrefs).
    /// </summary>
    public static class BtsRun
    {
        /// <summary>Set by the last scenario: the room should open as the debrief, not as the beginning.</summary>
        public static bool debriefPending;
        /// <summary>How many times the player has gone round the circle in this session.</summary>
        public static int loops;

        // Scenario 1 - the street and the hospital
        public static bool s1Played;
        public static float s1WatchSeconds;
        public static int s1AngryGestures;
        public static bool s1TimerFailed;

        // Scenario 2 - the queue and the apartment
        public static bool s2Played;
        public static float s2QuietSeconds;
        public static int s2Impatience, s2Empathy, s2Gestures, s2Explored;
        public static float s2WatchSeconds;
        public static bool s2CoinPicked, s2Paid;
        public static string s2Lines = "";
        public static string s2HarshLine = "";

        public static void ResetScenarios()
        {
            debriefPending = false;
            s1Played = false; s1WatchSeconds = 0f; s1AngryGestures = 0; s1TimerFailed = false;
            s2Played = false; s2QuietSeconds = 0f; s2Impatience = s2Empathy = s2Gestures = s2Explored = 0;
            s2WatchSeconds = 0f; s2CoinPicked = s2Paid = false; s2Lines = ""; s2HarshLine = "";
        }
    }
}
