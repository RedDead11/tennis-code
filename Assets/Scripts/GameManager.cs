using NaughtyAttributes;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum GameMode { Singleplayer, Multuplayer }
public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    public GameMode currentMode;

    [HorizontalLine(color: EColor.Red)]
    [Header("Court References")]
    public Transform player1CourtCenter; 
    public Transform player2CourtCenter; // can be used for AI as well

    public Player Player { get; private set; }

    /// <summary>A message for the main menu to show when we get back there (e.g. "The host left").</summary>
    public static string PendingMenuMessage;
    public Ball Ball { get; private set; }

    /// <summary>
    /// Returns the GameManager, creating one if a gameplay scene was started
    /// directly in the Editor (the real one lives in the Menu scene).
    /// </summary>
    public static GameManager EnsureInstance()
    {
        if (Instance != null) return Instance;

        Instance = FindAnyObjectByType<GameManager>();
        if (Instance == null)
        {
            var go = new GameObject("GameManager (auto)");
            Instance = go.AddComponent<GameManager>();
            Instance.currentMode = GameMode.Singleplayer;
        }
        return Instance;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // ─────────────────────────────────────────
    // Referencing
    // ─────────────────────────────────────────
    public void RegisterPlayer(Player player) { Player = player; }

    public void RegisterBall(Ball ball) { Ball = ball; }

    public void RegisterCourtCenters(Transform p1, Transform p2)
    {
        player1CourtCenter = p1;
        player2CourtCenter = p2;
    }

    // ─────────────────────────────────────────
    // Menu
    // ─────────────────────────────────────────

    public void StartSingleplayer()
    {
        currentMode = GameMode.Singleplayer;
        SceneManager.LoadScene("Singleplayer");
    }

    /// <summary>The networked player prefab. Players are spawned by NetMatch once the match scene
    /// is loaded (not automatically on connect, which would spawn them in the menu).</summary>
    public GameObject NetworkPlayerPrefab { get; private set; }

    void TakeOverPlayerSpawning()
    {
        var config = NetworkManager.Singleton.NetworkConfig;
        if (config.PlayerPrefab != null) NetworkPlayerPrefab = config.PlayerPrefab;
        config.PlayerPrefab = null;
    }

    /// <summary>Creates an online match and opens the court. Returns the join code for the guest.</summary>
    public async System.Threading.Tasks.Task<string> HostOnlineAsync()
    {
        currentMode = GameMode.Multuplayer;
        TakeOverPlayerSpawning();
        try
        {
            string code = await OnlineSession.HostAsync();
            NetworkManager.Singleton.SceneManager.LoadScene("Multiplayer", LoadSceneMode.Single);
            return code;
        }
        catch
        {
            currentMode = GameMode.Singleplayer;
            throw;
        }
    }

    /// <summary>Joins a match by code; the host's game then moves us onto its court.</summary>
    public async System.Threading.Tasks.Task JoinOnlineAsync(string code)
    {
        currentMode = GameMode.Multuplayer;
        TakeOverPlayerSpawning();
        try { await OnlineSession.JoinAsync(code); }
        catch
        {
            currentMode = GameMode.Singleplayer;
            throw;
        }
    }

    /// <summary>Leaves the online match (if any) and goes back to the main menu.</summary>
    public async void LeaveOnlineToMenu()
    {
        await OnlineSession.LeaveAsync();
        currentMode = GameMode.Singleplayer;
        Time.timeScale = 1f;
        SceneManager.LoadScene("Menu");
    }
}
