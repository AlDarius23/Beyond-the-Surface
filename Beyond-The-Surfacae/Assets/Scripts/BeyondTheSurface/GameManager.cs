using UnityEngine;

namespace BeyondTheSurface
{
    /// <summary>
    /// Holds the player's "personal anchor" data, written on the clipboard in the Retrospective room
    /// (your name, your parents, an old neighbour, a close friend), and the behaviour metrics of the current scene.
    /// Names are injected into the hospital chart and the mother's line (Scenario 1), the old woman at the till
    /// and the friend who texts you (Scenario 2). Metrics that must survive a scene change go to BtsRun.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Personal anchor (written on the clipboard in the Retrospective room)")]
        public string playerName = "";
        public string fatherName = "Ion Popescu";
        public string motherName = "Maria Popescu";
        [Tooltip("The old woman at the till in Scenario 2 is your neighbour")]
        public string neighbourName = "Elena";
        [Tooltip("The friend who texts you during Scenario 2")]
        public string friendName = "Radu";
        public int fatherAge = 58;
        public int motherAge = 55;

        [Header("Behaviour metrics (Scenario 1)")]
        public float watchLookSeconds;
        public int angryGestures;
        public bool timerFailed;

        [Header("Behaviour metrics (Scenario 2)")]
        public float s2QuietSeconds;
        public int s2Impatience;
        public int s2Empathy;
        public int s2Gestures;
        public float s2WatchSeconds;
        public bool s2CoinPicked;
        public bool s2Paid;
        public int s2Explored;
        public string s2Lines = "";

        void Awake()
        {
            Instance = this;
            playerName = PlayerPrefs.GetString("bts_player", playerName);
            neighbourName = PlayerPrefs.GetString("bts_neighbour", neighbourName);
            friendName = PlayerPrefs.GetString("bts_friend", friendName);
            fatherName = PlayerPrefs.GetString("bts_father", fatherName);
            motherName = PlayerPrefs.GetString("bts_mother", motherName);
            fatherAge = PlayerPrefs.GetInt("bts_fatherAge", fatherAge);
            motherAge = PlayerPrefs.GetInt("bts_motherAge", motherAge);
        }

        /// <summary>Everything from the clipboard at once.</summary>
        public void SetAll(string player, string father, string mother, string neighbour, string friend)
        {
            playerName = player; neighbourName = neighbour; friendName = friend;
            PlayerPrefs.SetString("bts_player", player);
            PlayerPrefs.SetString("bts_neighbour", neighbour);
            PlayerPrefs.SetString("bts_friend", friend);
            SetNames(father, mother, fatherAge, motherAge);
        }

        /// <summary>A new player starts from a blank clipboard.</summary>
        public static void ClearNames()
        {
            foreach (var k in new[] { "bts_player", "bts_neighbour", "bts_friend", "bts_father", "bts_mother" }) PlayerPrefs.DeleteKey(k);
            PlayerPrefs.Save();
        }

        public static string FirstName(string full) { full = (full ?? "").Trim(); int i = full.IndexOf(' '); return i > 0 ? full.Substring(0, i) : full; }

        public void SetNames(string father, string mother, int fAge, int mAge)
        {
            fatherName = father; motherName = mother; fatherAge = fAge; motherAge = mAge;
            PlayerPrefs.SetString("bts_father", father);
            PlayerPrefs.SetString("bts_mother", mother);
            PlayerPrefs.SetInt("bts_fatherAge", fAge);
            PlayerPrefs.SetInt("bts_motherAge", mAge);
            PlayerPrefs.Save();
        }
    }
}
