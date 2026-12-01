/*==========================================================================
Copyright © 2026 Charlie's Tenacity Ltd. All rights reserved.

This source code is proprietary and confidential. Unauthorised copying, modification, distribution or use is prohibited.
============================================================================*/

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using UnityEngine.Video;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
[RequireComponent(typeof(Rigidbody))]
public class CapsuleBehaviour : MonoBehaviour
{
    [Header("Landing")]
    [SerializeField, Min(0f)]
    private float successfulLandingMaxSpeed = 3f;

    [SerializeField, Min(0f)]
    private float crashMinSpeed = 8f;

    [SerializeField]
    private VideoPlayer crashVideoPlayer;

    [Header("Landing geometry")]
    [SerializeField, Range(0f, 90f)]
    private float successfulMaxSlope = 20f;

    [SerializeField, Range(0f, 90f)]
    private float crashSlope = 45f;

    [SerializeField, Range(0f, 180f)]
    private float successfulMaxMisalignment = 12f;

    [SerializeField, Range(0f, 180f)]
    private float crashMisalignment = 45f;

    [SerializeField, Min(0f)]
    private float legHalfSpacing = 0.45f;

    [SerializeField, Min(0f)]
    private float successfulMaxFootGap = 0.30f;

    [SerializeField, Min(0f)]
    private float crashFootGap = 0.75f;

    private bool roundStarted;
    private bool startingKinematicState;
    private bool roundFinished;
    private float resultsAt;
    private bool resultsShown;
    private bool scoreTableVisible;
    private bool nameEntryPending;
    private string playerName = "";
    private string scoreFileMessage;
    private bool scoreFileAvailable = true;
    private const int MaxHighScores = 10;
    private const float CrashResultsDelaySeconds = 10f;
    private readonly List<ScoreEntry> highScores = new List<ScoreEntry>();

    private sealed class ScoreEntry
    {
        public readonly int Score;
        public readonly string Name;

        public ScoreEntry(int score, string name)
        {
            Score = score;
            Name = name;
        }
    }
    private string landingMessage;

    public int? LandingScore { get; private set; }
    public float LastImpactSpeed { get; private set; }
    public float LastTerrainSlope { get; private set; }
    public float LastCapsuleMisalignment { get; private set; }
    public float LastFootGap { get; private set; }

    private const float EarthGravity = 9.81f;
    private const float GravityAcceleration = EarthGravity / 6f;
    private const float MotorAcceleration = EarthGravity / 2f;

    [SerializeField, Min(0f)]
    private float turnSpeedDegreesPerSecond = 60f;

    private Rigidbody capsule;
    private Vector3 steering;
    private bool motorFiring;
    private const double FuelCapacitySeconds = 300.0;

    [SerializeField]
    private LayerMask terrainLayers;

    private readonly HashSet<Collider> terrainContacts = new HashSet<Collider>();

    public double FuelSecondsRemaining { get; private set; } = FuelCapacitySeconds;

    private void OnCollisionEnter(Collision collision)
    {
        if (!roundStarted)
            return;

        Collider other = collision.collider;
        if ((terrainLayers.value & (1 << other.gameObject.layer)) == 0)
            return;

        if (terrainContacts.Add(other) && terrainContacts.Count == 1)
        {
            float impactSpeed = collision.relativeVelocity.magnitude;

            capsule.linearVelocity = Vector3.zero;
            capsule.angularVelocity = Vector3.zero;

            if (!roundFinished)
                EvaluateLanding(impactSpeed, collision.GetContact(0).normal);
        }
    }

    private void EvaluateLanding(float impactSpeed, Vector3 surfaceNormal)
    {
        roundFinished = true;
        scoreTableVisible = false;
        LastImpactSpeed = impactSpeed;
        LastTerrainSlope = Vector3.Angle(Vector3.up, surfaceNormal);
        LastCapsuleMisalignment = Vector3.Angle(capsule.rotation * Vector3.up, surfaceNormal);

        // Project the four corners of the square foot layout onto the contact normal.
        // The span is how much farther the last foot has to travel than the first.
        Vector3 scale = transform.lossyScale;
        Vector3 halfRight = capsule.rotation * (Vector3.right * (legHalfSpacing * scale.x));
        Vector3 halfForward = capsule.rotation * (Vector3.forward * (legHalfSpacing * scale.z));
        LastFootGap = 2f * (Mathf.Abs(Vector3.Dot(halfRight, surfaceNormal))
            + Mathf.Abs(Vector3.Dot(halfForward, surfaceNormal)));

        float crashThreshold = Mathf.Max(
            crashMinSpeed, successfulLandingMaxSpeed + 0.01f);

        if (impactSpeed >= crashThreshold
            || LastTerrainSlope >= Mathf.Max(crashSlope, successfulMaxSlope + 0.01f)
            || LastCapsuleMisalignment >= Mathf.Max(crashMisalignment, successfulMaxMisalignment + 0.01f)
            || LastFootGap >= Mathf.Max(crashFootGap, successfulMaxFootGap + 0.01f))
        {
            resultsAt = Time.unscaledTime + CrashResultsDelaySeconds;
            LandingScore = null;
            landingMessage = $"Crashed at {impactSpeed:F1} m/s";

            if (crashVideoPlayer != null && crashVideoPlayer.clip != null)
            {
                crashVideoPlayer.Play();
            }
            else
            {
                Debug.LogWarning("Assign a crash Video Player with a Video Clip.", this);
            }

            return;
        }

        bool damaged = impactSpeed > successfulLandingMaxSpeed
            || LastTerrainSlope > successfulMaxSlope
            || LastCapsuleMisalignment > successfulMaxMisalignment
            || LastFootGap > successfulMaxFootGap;

        int fuelScore = (int)System.Math.Round(
            FuelSecondsRemaining / FuelCapacitySeconds * 100_000.0);

        int score = damaged ? fuelScore - 50_000 : fuelScore;
        LandingScore = score;

        landingMessage = damaged
            ? $"damaged unable to take off!! score {score:N0}"
            : $"Successful landing congratulations!!, score {score:N0}";
        ShowResultsWhenReady();
    }

#if ENABLE_INPUT_SYSTEM
    private Keyboard scoreKeyboard;

    private void SetScoreKeyboard(Keyboard keyboard)
    {
        if (ReferenceEquals(scoreKeyboard, keyboard))
            return;

        if (scoreKeyboard != null)
            scoreKeyboard.onTextInput -= AppendScoreCharacter;
        scoreKeyboard = keyboard;
        if (scoreKeyboard != null)
            scoreKeyboard.onTextInput += AppendScoreCharacter;
    }

    private void OnDisable()
    {
        SetScoreKeyboard(null);
    }
#endif

    private void AppendScoreCharacter(char character)
    {
        if (nameEntryPending && playerName.Length < 20 &&
            character >= ' ' && character <= '~' &&
            "[],=".IndexOf(character) < 0)
            playerName += character;
    }

    private void ShowResultsWhenReady()
    {
        if (!roundFinished || resultsShown || Time.unscaledTime < resultsAt)
            return;

        resultsShown = true;
        scoreTableVisible = true;
        nameEntryPending = scoreFileAvailable && LandingScore.HasValue &&
            (highScores.Count < MaxHighScores ||
                LandingScore.Value > highScores[MaxHighScores - 1].Score);
    }

    private void OnGUI()
    {
        if (roundStarted && !scoreTableVisible)
            return;

        float width = scoreTableVisible ? 480f : 600f;
        float height = scoreTableVisible ? 470f : 560f;
        float scale = Mathf.Min(2f, Mathf.Min(
            (Screen.width - 16f) / width, (Screen.height - 16f) / height));
        if (scale <= 0f)
            return;

        var panel = new Rect((Screen.width / scale - width) / 2f,
            (Screen.height / scale - height) / 2f, width, height);
        Matrix4x4 previousMatrix = GUI.matrix;
        GUI.matrix = previousMatrix * Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        try
        {
            DrawDialogueBackground(panel);
            const float padding = 12f;
            var content = new Rect(panel.x + padding, panel.y + padding,
                panel.width - 2f * padding, panel.height - 2f * padding);
            GUILayout.BeginArea(content);
            if (scoreTableVisible)
                DrawHighScores();
            else
                DrawStartScreen();
            GUILayout.EndArea();
        }
        finally
        {
            GUI.matrix = previousMatrix;
        }
    }

    private static void DrawDialogueBackground(Rect area)
    {
        if (Event.current.type != EventType.Repaint)
            return;

        Color previousColor = GUI.color;
        GUI.color = new Color(0.04f, 0.05f, 0.07f, 0.75f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    private void DrawStartScreen()
    {
        var heading = new GUIStyle(GUI.skin.label)
        {
            fontSize = 20,
            fontStyle = FontStyle.Bold
        };
        var paragraph = new GUIStyle(GUI.skin.label) { wordWrap = true };

        GUILayout.Label("Moon Lander", heading);
        GUILayout.Label("   by Charlie Swires all rights reserved");
        GUILayout.Label("Press Enter to start   •   H for high scores   •   Q to quit");

        GUILayout.Space(8f);
        GUILayout.Label("Apollo 11", heading);
        GUILayout.Label("On 20 July 1969, Apollo 11 landed in the Moon’s Sea of Tranquility. "
            + "Neil Armstrong manually steered Eagle past a crater and boulders to a safer "
            + "landing spot. He became the first person to step onto the Moon. Buzz Aldrin "
            + "followed while Michael Collins orbited above in Columbia. "
            + "Source: NASA’s Apollo 11 Lunar Surface Journal.", paragraph);

        GUILayout.Space(8f);
        GUILayout.Label("Flight controls", heading);
        GUILayout.Label("W / S  Tilt forward or back     A / D  Tilt side to side");
        GUILayout.Label("Left / Right arrows  Spin     Hold Space  Fire the engine");
        GUILayout.Label("H  Toggle high scores     Q  Quit     R  Restart after results");

        GUILayout.Space(8f);
        GUILayout.Label("Landing and scoring", heading);
        GUILayout.Label("You have five minutes of engine burn time. Aim for a gentle touchdown "
            + "on shallow terrain, align the capsule with the slope, and bring all four feet "
            + "down together.", paragraph);
        GUILayout.Label($"Safe limits: {successfulLandingMaxSpeed:0.##} m/s impact speed, "
            + $"{successfulMaxSlope:0.#}° slope, {successfulMaxMisalignment:0.#}° tilt relative "
            + $"to the terrain, and {successfulMaxFootGap:0.##} m foot gap. "
            + "Exceeding any safe limit damages the capsule and ends the flight.", paragraph);
        GUILayout.Label($"Crash at {Mathf.Max(crashMinSpeed, successfulLandingMaxSpeed + 0.01f):0.##} m/s, "
            + $"{Mathf.Max(crashSlope, successfulMaxSlope + 0.01f):0.##}° slope, "
            + $"{Mathf.Max(crashMisalignment, successfulMaxMisalignment + 0.01f):0.##}° relative tilt "
            + $"or {Mathf.Max(crashFootGap, successfulMaxFootGap + 0.01f):0.##} m foot gap.", paragraph);
        GUILayout.Label("Score 1,000 points per percentage point of fuel left. Damage costs "
            + "50,000 points. A crash earns no score and shows results after 10 seconds. "
            + "If you make the top ten, type your name and press Enter.", paragraph);
    }

    private void DrawHighScores()
    {
        GUILayout.Label("High Scores");
        if (resultsShown)
        {
            GUILayout.Label(landingMessage);
            GUILayout.Label($"Speed {LastImpactSpeed:F1} m/s   Slope {LastTerrainSlope:F1}°   "
                + $"Tilt {LastCapsuleMisalignment:F1}°   Foot gap {LastFootGap:F2} m");
        }

        if (highScores.Count == 0)
            GUILayout.Label("No scores yet.");

        for (int i = 0; i < highScores.Count; i++)
        {
            ScoreEntry entry = highScores[i];
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{i + 1}. {entry.Name}");
            GUILayout.FlexibleSpace();
            GUILayout.Label(entry.Score.ToString("N0"));
            GUILayout.EndHorizontal();
        }

        if (nameEntryPending)
        {
            GUILayout.Label("Your score made the table. Type your name and press Enter.");
            GUILayout.Box(playerName + "_", GUILayout.ExpandWidth(true));
        }

        if (!string.IsNullOrEmpty(scoreFileMessage))
            GUILayout.Label(scoreFileMessage);

        if (!nameEntryPending)
        {
            string controls = resultsShown ? "R to restart   Q to exit" : "H to close   Q to exit";
            GUILayout.Label(roundStarted ? controls : "Enter to start   " + controls);
        }
    }

    private string ScoreFilePath =>
        Path.Combine(Application.persistentDataPath, "capsule-scores.bin");

    private void LoadHighScores()
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(ScoreFilePath);
            ApplySaturnXor(bytes);
            string contents = Encoding.ASCII.GetString(bytes);
            if (contents == "[]")
                return;

            if (contents.Length < 2 || contents[0] != '[' || contents[contents.Length - 1] != ']')
                throw new FormatException("Invalid score table.");

            var loaded = new List<ScoreEntry>();
            string body = contents.Substring(1, contents.Length - 2);
            foreach (string row in Regex.Split(body, @"(?<=\]), "))
            {
                Match match = Regex.Match(row, @"\AScoreName \[score=(-?[0-9]+), name=([ -~]{1,20})\]\z");
                if (!match.Success || !int.TryParse(match.Groups[1].Value,
                    NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int score))
                    throw new FormatException("Invalid score row.");

                InsertScore(loaded, new ScoreEntry(score, match.Groups[2].Value));
            }
            highScores.AddRange(loaded);
        }
        catch (FileNotFoundException)
        {
            // The first qualifying score creates the file.
        }
        catch (DirectoryNotFoundException)
        {
            // The first save creates the directory if needed.
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
            ex is FormatException)
        {
            scoreFileAvailable = false;
            scoreFileMessage = "The score file could not be read. Saving is disabled for this round.";
            Debug.LogWarning($"Could not load capsule scores: {ex.Message}", this);
        }
    }

    private void SaveQualifyingScore()
    {
        string name = Regex.Replace(playerName.Trim(), @"[^ -~]|[\[\],=]", "").Trim();
        if (name.Length == 0)
            name = "PLAYER";

        var updated = new List<ScoreEntry>(highScores);
        InsertScore(updated, new ScoreEntry(LandingScore.Value, name));

        var rows = new List<string>(updated.Count);
        foreach (ScoreEntry entry in updated)
        {
            rows.Add($"ScoreName [score={entry.Score.ToString(CultureInfo.InvariantCulture)}, "
                + $"name={entry.Name}]");
        }

        byte[] bytes = Encoding.ASCII.GetBytes("[" + string.Join(", ", rows) + "]");
        ApplySaturnXor(bytes);

        string path = ScoreFilePath;
        string temporaryPath = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Application.persistentDataPath);
            File.WriteAllBytes(temporaryPath, bytes);
            if (File.Exists(path))
                File.Replace(temporaryPath, path, null);
            else
                File.Move(temporaryPath, path);

            highScores.Clear();
            highScores.AddRange(updated);
            scoreFileMessage = null;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
            ex is PlatformNotSupportedException)
        {
            scoreFileMessage = "The score could not be saved to disk.";
            Debug.LogWarning($"Could not save capsule scores: {ex.Message}", this);
        }

        nameEntryPending = false;
    }

    private static void InsertScore(List<ScoreEntry> entries, ScoreEntry entry)
    {
        int index = entries.FindIndex(existing => existing.Score < entry.Score);
        entries.Insert(index < 0 ? entries.Count : index, entry);
        if (entries.Count > MaxHighScores)
            entries.RemoveAt(MaxHighScores);
    }

    private static void ApplySaturnXor(byte[] bytes)
    {
        // Reproduce java.util.Random(73890).nextDouble() exactly.
        const ulong multiplier = 25214903917UL;
        const ulong mask = (1UL << 48) - 1;
        ulong state = (73890UL ^ multiplier) & mask;
        for (int i = 0; i < bytes.Length; i++)
        {
            state = unchecked(state * multiplier + 11UL) & mask;
            ulong high = state >> 22;
            state = unchecked(state * multiplier + 11UL) & mask;
            ulong low = state >> 21;
            double nextDouble = ((high << 27) | low) / 9007199254740992.0;
            bytes[i] ^= (byte)(nextDouble * 255.0);
        }
    }

    private void RestartRound()
    {
        Scene scene = gameObject.scene;
        if (scene.buildIndex >= 0)
        {
            SceneManager.LoadScene(scene.buildIndex);
            return;
        }

#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(scene.path))
        {
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scene.path, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        scoreFileMessage = "Save the scene before restarting.";
    }

    private static void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnCollisionExit(Collision collision)
    {
        terrainContacts.Remove(collision.collider);
    }

    private void Awake()
    {
        capsule = GetComponent<Rigidbody>();
        capsule.useGravity = false;
        startingKinematicState = capsule.isKinematic;
        capsule.isKinematic = true;
        LoadHighScores();
    }

    private void Update()
    {
        ShowResultsWhenReady();
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        SetScoreKeyboard(nameEntryPending ? keyboard : null);
        if (keyboard == null)
        {
            steering = Vector3.zero;
            motorFiring = false;
            return;
        }

        steering = new Vector3(
            Axis(keyboard.wKey.isPressed, keyboard.sKey.isPressed),
            Axis(keyboard.rightArrowKey.isPressed, keyboard.leftArrowKey.isPressed),
            Axis(keyboard.aKey.isPressed, keyboard.dKey.isPressed));

        motorFiring = keyboard.spaceKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
        steering = new Vector3(
            Axis(Input.GetKey(KeyCode.W), Input.GetKey(KeyCode.S)),
            Axis(Input.GetKey(KeyCode.RightArrow), Input.GetKey(KeyCode.LeftArrow)),
            Axis(Input.GetKey(KeyCode.A), Input.GetKey(KeyCode.D)));

        motorFiring = Input.GetKey(KeyCode.Space);
#endif
#if ENABLE_INPUT_SYSTEM
        bool enterPressed = keyboard.enterKey.wasPressedThisFrame ||
            keyboard.numpadEnterKey.wasPressedThisFrame;
        bool quitPressed = keyboard.qKey.wasPressedThisFrame;
        bool scoresPressed = keyboard.hKey.wasPressedThisFrame;
        bool restartPressed = keyboard.rKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        bool enterPressed = Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter);
        bool quitPressed = Input.GetKeyDown(KeyCode.Q);
        bool scoresPressed = Input.GetKeyDown(KeyCode.H);
        bool restartPressed = Input.GetKeyDown(KeyCode.R);
#else
        bool enterPressed = false;
        bool quitPressed = false;
        bool scoresPressed = false;
        bool restartPressed = false;
#endif

        // While entering a name, H, Q, and R are ordinary text.
        if (nameEntryPending)
        {
#if ENABLE_INPUT_SYSTEM
            bool backspace = keyboard.backspaceKey.wasPressedThisFrame;
            bool submit = keyboard.enterKey.wasPressedThisFrame ||
                keyboard.numpadEnterKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            foreach (char character in Input.inputString)
                AppendScoreCharacter(character);

            bool backspace = Input.GetKeyDown(KeyCode.Backspace);
            bool submit = Input.GetKeyDown(KeyCode.Return) ||
                Input.GetKeyDown(KeyCode.KeypadEnter);
#else
            bool backspace = false;
            bool submit = false;
#endif
            if (backspace && playerName.Length > 0)
                playerName = playerName.Substring(0, playerName.Length - 1);
            if (submit)
                SaveQualifyingScore();
            return;
        }

        if (quitPressed)
            QuitGame();
        else if (enterPressed && !roundStarted)
        {
            roundStarted = true;
            scoreTableVisible = false;
            capsule.isKinematic = startingKinematicState;
        }
        else if (restartPressed && resultsShown)
            RestartRound();
        else if (scoresPressed && !resultsShown)
            scoreTableVisible = !scoreTableVisible;
    }

    private void FixedUpdate()
    {
        if (!roundStarted)
            return;

        if (roundFinished)
        {
            capsule.linearVelocity = Vector3.zero;
            capsule.angularVelocity = Vector3.zero;
            return;
        }

        // A disabled or destroyed collider can disappear while still in contact.
        terrainContacts.RemoveWhere(other =>
            other == null || !other.enabled || !other.gameObject.activeInHierarchy);

        bool touchingTerrain = terrainContacts.Count > 0;
        Quaternion orientation = capsule.rotation;

        if (steering.sqrMagnitude > 0f)
        {
            float angle = turnSpeedDegreesPerSecond * Time.fixedDeltaTime;
            Quaternion localTurn = Quaternion.AngleAxis(angle, steering.normalized);
            orientation *= localTurn;
            capsule.MoveRotation(orientation);
        }

        float stepSeconds = Time.fixedDeltaTime;
        double burnSeconds = motorFiring
            ? System.Math.Min(FuelSecondsRemaining, stepSeconds): 0.0;

        Vector3 acceleration = touchingTerrain
            ? Vector3.zero
            : Vector3.down * GravityAcceleration;

        if (burnSeconds > 0.0)
        {
            // Scale the last physics step if there is only a fraction of a step left.
            float burnFraction = (float)(burnSeconds / stepSeconds);
            acceleration += (orientation * Vector3.up)
                * (MotorAcceleration * burnFraction);

            FuelSecondsRemaining -= burnSeconds;
        }
        else if (touchingTerrain)
        {
            capsule.linearVelocity = Vector3.zero;
            capsule.angularVelocity = Vector3.zero;
        }

        if (acceleration.sqrMagnitude > 0f)
            capsule.AddForce(acceleration, ForceMode.Acceleration);
    }

    private static float Axis(bool positive, bool negative)
    {
        return (positive ? 1f : 0f) - (negative ? 1f : 0f);
    }
}
