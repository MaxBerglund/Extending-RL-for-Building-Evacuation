// ========================================================
// SHARED CONSTANTS - Must match constants.h in repo root!
// ========================================================

//using System.Data;
using System.Security.Cryptography.X509Certificates;

public static class Constants
{
    // --- Action space ---
    // public const int DirectionSize = 8;
    // public const int SpeedSize = 3;

    // --- Egocentric state space ---
    public const int NumSector = 15;
    public const int NumDisc = 4;
    public const int NumRelvel = 8;
    public const int EgoStateSize = 960;

    // --- Allocentric state space ---
    public const float CircleGridM = 30.0f;
    public const float CircleGridN = 30.0f;
    public const float NymbleGridM = 100.0f;
    public const float NymbleGridN = 100.0f;
    // public const float NyaMatsalenGridM = 50.0f;
    // public const float NyaMatsalenGridN = 40.0f;

    // Time
    public const float TimeStep = 0.5f;

    public const float TrialDurationNymble = 600.0f;
    public const float TrialDurationNyaMatsalen = 400.0f;
    public const float TrialDurationCircle = 200.0f; 

    // --- Network ---
    public const int BrainPort = 7890;

    // Urgency
    public const float DISCOUNT_FACTOR_DECAY = 0.05f;

    public const float FAST_SPEED = 3.0f;
    public const float SLOW_SPEED = 2.0f;
}
