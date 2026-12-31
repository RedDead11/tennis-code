using TMPro;
using UnityEngine;

public class ScoreManager : MonoBehaviour
{
    public static ScoreManager Instance;

    [Header("Score")]
    public int playerPoints = 0;
    public int aiPoints = 0;
    public int playerGames = 0;
    public int aiGames = 0;
    public int playerSets = 0;
    public int aiSets = 0;

    [Header("Match Rules")]
    [Tooltip("Games needed to win a set (must also lead by 2, or win 7-6).")]
    public int gamesPerSet = 6;
    [Tooltip("Sets needed to win the match (2 = best of 3).")]
    public int setsToWin = 2;

    [Header("UI")]
    [SerializeField] TextMeshProUGUI playerScoreText;
    [SerializeField] TextMeshProUGUI aiScoreText;
    [SerializeField] TextMeshProUGUI resetPromptText;
    [SerializeField] TextMeshProUGUI gameStateText;   // shows "Deuce", "Advantage", "Game!" etc
    [Tooltip("How long announcements like 'Game Player' stay on screen.")]
    public float announcementDuration = 2f;

    static readonly string[] POINT_NAMES = { "0", "15", "30", "40" };

    // ── Tiebreak (at 6–6: first to 7 points, win by 2) ──
    public bool InTiebreak { get; private set; }
    public int tiebreakPlayer, tiebreakAi;

    /// <summary>Points played in the current game (decides deuce/ad court and tiebreak serve order).</summary>
    public int PointsPlayedThisGame => InTiebreak ? tiebreakPlayer + tiebreakAi : playerPoints + aiPoints;

    /// <summary>The match has been won; play stops and the end screen shows.</summary>
    public bool MatchOver { get; private set; }
    public bool PlayerWonMatch { get; private set; }
    /// <summary>Finished sets, from the player's side, e.g. "6-4", "6-7(5)".</summary>
    public readonly System.Collections.Generic.List<string> SetScores = new System.Collections.Generic.List<string>();

    // ─────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────

    void Awake()
    {
        Instance = this;
        setsToWin = MatchSettings.SetsToWin; // chosen on the match setup screen
        if (GetComponent<ServeController>() == null) gameObject.AddComponent<ServeController>();
        if (GetComponent<MatchStats>() == null) gameObject.AddComponent<MatchStats>();
        if (MatchSettings.Practice && GetComponent<PracticeMode>() == null) gameObject.AddComponent<PracticeMode>();
    }

    void Start()
    {
        UpdateUI();
        HideResetPrompt();
        HideGameState();
    }

    // ─────────────────────────────────────────
    // Score
    // ─────────────────────────────────────────

    public void AddScore(bool playerScored)
    {
        if (MatchOver || MatchSides.IsGuest) return; // the online guest mirrors the host's score
        if (InTiebreak) { AddTiebreakPoint(playerScored); return; }

        if (playerScored) playerPoints++;
        else aiPoints++;

        // Deuce handling: both at 3 (40-40) or more
        bool isDeuce = playerPoints >= 3 && aiPoints >= 3;
        bool playerAdv = isDeuce && playerPoints == aiPoints + 1;
        bool aiAdv = isDeuce && aiPoints == playerPoints + 1;
        bool playerWon = isDeuce ? playerPoints == aiPoints + 2 : playerPoints > 3;
        bool aiWon = isDeuce ? aiPoints == playerPoints + 2 : aiPoints > 3;

        if (playerWon || aiWon)
        {
            WinGame(playerWon);
            return;
        }

        if (playerAdv) ShowGameState("Advantage Player", sticky: true);
        else if (aiAdv) ShowGameState("Advantage AI", sticky: true);
        else if (isDeuce) ShowGameState("Deuce", sticky: true);
        else HideGameState();

        UpdateUI();

        // Umpire's call (the player serves, so their score is read first)
        if (playerAdv) MatchEvents.RaiseCall("ADVANTAGE YOU", CallKind.Advantage, true);
        else if (aiAdv) MatchEvents.RaiseCall("ADVANTAGE " + MatchSides.Opponent, CallKind.Advantage, false);
        else if (isDeuce) MatchEvents.RaiseCall("DEUCE", CallKind.Deuce, playerScored);
        else
        {
            // The server's score is called first
            bool aiServing = ServeController.Active && !ServeController.Instance.PlayerServing;
            string call = aiServing ? PointCall(aiPoints, playerPoints) : PointCall(playerPoints, aiPoints);
            MatchEvents.RaiseCall(call, CallKind.Point, playerScored);
        }
        MatchEvents.RaiseScoreChanged();
    }

    static readonly string[] CALL_NAMES = { "LOVE", "FIFTEEN", "THIRTY", "FORTY" };

    static string PointCall(int you, int ai) =>
        you == ai ? $"{CALL_NAMES[you]}–ALL" : $"{CALL_NAMES[you]}–{CALL_NAMES[ai]}";

    void AddTiebreakPoint(bool playerScored)
    {
        if (playerScored) tiebreakPlayer++; else tiebreakAi++;
        int a = playerScored ? tiebreakPlayer : tiebreakAi, b = playerScored ? tiebreakAi : tiebreakPlayer;

        if (a >= 7 && a - b >= 2)
        {
            int loserPts = Mathf.Min(tiebreakPlayer, tiebreakAi);
            InTiebreak = false;
            tiebreakPlayer = tiebreakAi = 0;
            WinGame(playerScored, tiebreakLoserPoints: loserPts);
            return;
        }

        UpdateUI();
        MatchEvents.RaiseCall($"TIEBREAK  {tiebreakPlayer}–{tiebreakAi}", CallKind.Point, playerScored);
        MatchEvents.RaiseScoreChanged();
    }

    void WinGame(bool playerWon, int tiebreakLoserPoints = -1)
    {
        playerPoints = 0;
        aiPoints = 0;
        if (playerWon) playerGames++; else aiGames++;
        if (ServeController.Instance != null) ServeController.Instance.OnGameEnded(); // serve changes hands

        // 6–6: the set is decided by a tiebreak
        if (playerGames == gamesPerSet && aiGames == gamesPerSet)
        {
            InTiebreak = true;
            tiebreakPlayer = tiebreakAi = 0;
            if (ServeController.Instance != null) ServeController.Instance.OnTiebreakStarted();
            UpdateUI();
            MatchEvents.RaiseCall("TIEBREAK", CallKind.Game, playerWon);
            MatchEvents.RaiseScoreChanged();
            return;
        }

        string who = playerWon ? "Player" : "AI";
        int winnerGames = playerWon ? playerGames : aiGames;
        int loserGames = playerWon ? aiGames : playerGames;

        bool setWon = (winnerGames >= gamesPerSet && winnerGames - loserGames >= 2)
                      || winnerGames == gamesPerSet + 1; // 7-5 or 7-6

        string youOrAi = playerWon ? "YOU" : MatchSides.Opponent;

        if (!setWon)
        {
            ShowGameState($"Game {who}");
            UpdateUI();
            MatchEvents.RaiseCall($"GAME, {youOrAi}", CallKind.Game, playerWon);
            MatchEvents.RaiseScoreChanged();
            return;
        }

        if (playerWon) playerSets++; else aiSets++;
        string setScore = $"{Mathf.Max(playerGames, aiGames)}-{Mathf.Min(playerGames, aiGames)}";
        string tb = tiebreakLoserPoints >= 0 ? $"({tiebreakLoserPoints})" : "";
        SetScores.Add($"{playerGames}-{aiGames}{tb}");
        playerGames = 0;
        aiGames = 0;

        if ((playerWon ? playerSets : aiSets) >= setsToWin)
        {
            // Match over: keep the final score on screen; the end screen takes it from here
            MatchOver = true;
            PlayerWonMatch = playerWon;
            ShowGameState($"{who} Wins the Match!");
            MatchEvents.RaiseCall(playerWon ? "GAME, SET & MATCH" : "MATCH, " + MatchSides.Opponent, CallKind.Match, playerWon);
        }
        else
        {
            ShowGameState($"Set {who} {setScore}");
            MatchEvents.RaiseCall($"SET, {youOrAi}  {setScore}", CallKind.Set, playerWon);
        }

        UpdateUI();
        MatchEvents.RaiseScoreChanged();
    }

    /// <summary>Online guest: copy the host's score (already flipped so "player" is the guest).</summary>
    public void ApplyMirror(int pPoints, int aPoints, int pGames, int aGames, int pSets, int aSets, int tbP, int tbA,
                            bool tiebreak, bool matchOver, bool playerWonMatch, int sets, string[] setScores)
    {
        playerPoints = pPoints; aiPoints = aPoints; playerGames = pGames; aiGames = aGames; playerSets = pSets; aiSets = aSets;
        tiebreakPlayer = tbP; tiebreakAi = tbA; InTiebreak = tiebreak;
        MatchOver = matchOver; PlayerWonMatch = playerWonMatch; setsToWin = sets;
        SetScores.Clear();
        SetScores.AddRange(setScores);
        UpdateUI();
    }

    public void ResetScore()
    {
        playerPoints = aiPoints = 0;
        playerGames = aiGames = 0;
        playerSets = aiSets = 0;
        InTiebreak = false; tiebreakPlayer = tiebreakAi = 0;
        MatchOver = false;
        SetScores.Clear();
        if (ServeController.Instance != null) ServeController.Instance.ResetMatch();
        HideGameState();
        UpdateUI();
        MatchEvents.RaiseScoreChanged();
    }

    // ─────────────────────────────────────────
    // Prompt
    // ─────────────────────────────────────────

    public void ShowResetPrompt()
    {
        if (resetPromptText != null)
        {
            resetPromptText.gameObject.SetActive(true);
            resetPromptText.text = $"Press {GameInput.Prompt(GameInput.NextPoint)} to continue";
        }
    }

    public void HideResetPrompt()
    {
        if (resetPromptText != null)
            resetPromptText.gameObject.SetActive(false);
    }

    // ─────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────

    void UpdateUI()
    {
        bool isDeuce = playerPoints >= 3 && aiPoints >= 3;

        // During deuce/advantage, show 40-40; the state text says who has Adv
        string playerDisplay = isDeuce ? "40" : POINT_NAMES[Mathf.Min(playerPoints, 3)];
        string aiDisplay = isDeuce ? "40" : POINT_NAMES[Mathf.Min(aiPoints, 3)];

        if (playerScoreText != null)
            playerScoreText.text = $"You: {playerDisplay}   Games {playerGames}  Sets {playerSets}";
        if (aiScoreText != null)
            aiScoreText.text = $"AI: {aiDisplay}   Games {aiGames}  Sets {aiSets}";
    }

    // sticky = stays until the next point (Deuce / Advantage);
    // otherwise it hides itself after announcementDuration.
    void ShowGameState(string message, bool sticky = false)
    {
        if (gameStateText == null) return;

        CancelInvoke(nameof(HideGameState));
        gameStateText.gameObject.SetActive(true);
        gameStateText.text = message;

        if (!sticky)
            Invoke(nameof(HideGameState), announcementDuration);
    }

    void HideGameState()
    {
        if (gameStateText != null)
            gameStateText.gameObject.SetActive(false);
    }
}
