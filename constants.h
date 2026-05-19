// ========================================================
// SINGLE SOURCE OF TRUTH - Shared constants for the project
// Used by: C++ (via #include) and Unity/C# (via file read)
// ========================================================

// --- Action space ---
#define DIRECTION_SIZE 8
#define SPEED_SIZE     3

// --- Egocentric state space ---
#define NUM_SECTOR     15
#define NUM_DISC       4
#define NUM_RELVEL     8
#define EGO_STATE_SIZE 960

// --- Allocentric state space ---
#define NUM_PC         10000

// --- RL hyperparameters ---
#define RL_ALPHA       0.01
#define RL_GAMMA_SLOW  0.95
#define RL_GAMMA_FAST  0.90
#define RL_EPSILON     0.80
#define RL_LAMBDA      0.50
#define RL_RHO         1.00  // importance-sampling

// --- Network ---
#define BRAIN_PORT     7890

// Urgency
#define DISCOUNT_FACTOR_DECAY 0.05f

#define TIME_STEP 0.5f

#define MAX_TRAIN_LOG_WRITES 500      // Stop training after this many trial_log writes per agent
#define MAX_ITER_EVAL 25