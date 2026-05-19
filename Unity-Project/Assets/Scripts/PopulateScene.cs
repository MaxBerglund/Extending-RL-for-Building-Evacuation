using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.IO;
using UnityEngine.UI;
using System.Net.Sockets;
using System.Net;
using System;

// This script is responsible for populating the scene with agents and managing the overall simulation loop, including communication with the RL brain via UDP sockets.
public partial class PopulateScene : MonoBehaviour
{
    enum ScenarioType
    {
        Nymble,
        NymbleMulti,
        CircleMulti,
        Circle,
        NarrowPassage,
        Crossing,
        Photoshoot,
        Hallway,
        NyaMatsalen,
        NyaMatsalenMulti
    }

    [SerializeField]
    public int numOfWalkers;

    [SerializeField]
    public int numOfFastWalkers = 0;

    [SerializeField]
    public int numOfSlowWalkers = 0;

    [SerializeField]
    bool UseSpeedGroupColors = true;

    [SerializeField]
    Color SlowWalkerColor = new Color(1.0f, 0.45f, 0.15f);

    [SerializeField]
    Color FastWalkerColor = new Color(0.1f, 0.65f, 1.0f);

    private void SyncWalkerCounts()
    {
        // Ensure that the total number of walkers is consistent with the sum of fast and slow walkers, and that none of the counts are negative.s
        numOfFastWalkers = Mathf.Max(0, numOfFastWalkers);
        numOfSlowWalkers = Mathf.Max(0, numOfSlowWalkers);
        numOfWalkers = numOfFastWalkers + numOfSlowWalkers;
    }

    // This method is called whenever a serialized field is changed in the Unity Editor, allowing us to ensure that the number of walkers is consistent with the sum of fast and slow walkers. 
    private void OnValidate()
    {
        SyncWalkerCounts();
    }

    [SerializeField]
    public bool ResetOnCollision = true;

    [SerializeField]
    bool Learning;

    [SerializeField]
    float TimeScale = 40f;

    [SerializeField]
    float GoalSphereSize = 2.0f;

    [SerializeField]
    ScenarioType Scenario = ScenarioType.CircleMulti;

    [SerializeField]
    bool SlowMotion = false;

    [SerializeField]
    bool CameraOn = true;

    [SerializeField]
    bool RandomReset;

    [SerializeField]
    float RandomResetXMin = -15f;

    [SerializeField]
    float RandomResetXMax = 15f;

    [SerializeField]
    float RandomResetZMin = -15f;

    [SerializeField]
    float RandomResetZMax = 15f;

    [SerializeField]
    bool AnimationOff = true;

    [SerializeField]
    bool VizCollisionCells = false;

    [SerializeField]
    bool VizPlaceCell = false;

    [SerializeField]
    bool VizRewards = false;

    [SerializeField]
    bool VizTrail = false;

    [SerializeField]
    GameObject HumanPrefab;

    [SerializeField]
    GameObject agentPrefab;

    GameObject[] agent;

    /* UDP socket and channel set-up */

    public Socket[] socket;
    string THIS_IP = "127.0.0.1";
    string BESKOW_IP = "193.11.167.133";
    int PORT = Constants.BrainPort;

    /* Episode variables */

    int frameRate = 30;
    float trial_duration = 200.0F; //100.0F; //1000.0F; // sec // MAX: Modify to make simulations take less/more time
    float time_per_update = Constants.TimeStep; // in sec
    float[] reset_counter;

    /* Timing */
    float[] TimeStart;
    float[] TimeToGoal;
    StreamWriter[] sr;

    // Awake is called when the script instance is being loaded
    void Awake()
    {
        SyncWalkerCounts();
        agent = new GameObject[numOfWalkers];

        GenerateAgent();
    }

    // Start is called before the first frame update
    void Start()
    {
        Application.targetFrameRate = -1; // -1 = Kör så snabbt du bara kan, obegränsat!
        Time.fixedDeltaTime = time_per_update;
        Application.runInBackground = true;

        Time.timeScale = SlowMotion ? 1f : Mathf.Max(1f, TimeScale);
        Time.maximumDeltaTime = 10.0f;    // Tillåt Unity att simulera 10 (istället för 0.33) speksekunder per bild!
        QualitySettings.vSyncCount = 0;   // Stäng av VSync så frames inte begränsar

        reset_counter = new float[numOfWalkers];
        for (int i = 0; i < numOfWalkers; i++)
            reset_counter[i] = trial_duration;

        /* UDP set-up */

        socket = new Socket[numOfWalkers];
        for (int idx = 0; idx < numOfWalkers; idx++)
        {
            socket[idx] = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            IPEndPoint brain_EP = new IPEndPoint(IPAddress.Any, PORT + idx);
            socket[idx].Bind(brain_EP);
        }

        /* Timing */

        sr = new StreamWriter[numOfWalkers];
        TimeStart = new float[numOfWalkers];
        TimeToGoal = new float[numOfWalkers];
        for (int idx = 0; idx < numOfWalkers; idx++)
        {
            // Create data folder if it doesn't exist
            // This is needed for the data to be saved
            string dataPath = System.IO.Path.Combine(Application.dataPath, "../../rl-brain/data");
            if (!System.IO.Directory.Exists(dataPath))
            {
                System.IO.Directory.CreateDirectory(dataPath);
            }
            sr[idx] = File.CreateText(System.IO.Path.Combine(dataPath, "TimeToGoal" + idx + ".log"));
            TimeStart[idx] = 0.0f;
            TimeToGoal[idx] = -1.0f;
        }

        // Disable camera rendering during training for performance
        if (!CameraOn && Camera.main != null)
            Camera.main.enabled = false;
    }

    // Update is called once per frame
    void Update()
    {
    }

    // FixedUpdate is called every fixed timestep
    void FixedUpdate()
    {
        IPEndPoint sender;
        EndPoint Remote;

        if (agent.Length < numOfWalkers)
            return;

        // check for active UDP queue or abandon
        for (int idx = 0; idx < numOfWalkers; idx++)
        {
            // Lägg till en säkerhetskoll för att undvika NullReference
            if (socket == null || idx >= socket.Length || socket[idx] == null)
            {
                continue; // Hoppa över denna agent om socketen saknas
            }
            if (socket[idx].Available <= 0)
            {
                agent[idx].GetComponent<QAgent>().set_udp(new float[2] { 0.0f, 0.0f }, true);
                return;
            }
        }

        // compute globalReset variable
        float global_reset = 0.0f;
        for (int reset_idx = 0; reset_idx < numOfWalkers; reset_idx++)
            global_reset += reset_counter[reset_idx];

        // execute brain update
        try
        {
            for (int idx = 0; idx < numOfWalkers; idx++)
            {
                // finding any client
                sender = new IPEndPoint(IPAddress.Any, PORT + idx);
                Remote = (EndPoint)(sender);

                // receive action
                byte[] data_in = new byte[256];
                float[] motor_command = new float[2];

                socket[idx].ReceiveFrom(data_in, 2 * sizeof(float), 0, ref Remote);

                motor_command[0] = BitConverter.ToSingle(data_in, 0);
                motor_command[1] = BitConverter.ToSingle(data_in, sizeof(float));

                // Check for collision (either via OnTriggerEnter OR by detecting negative collision reward)
                bool send_local_reset = false;
                bool crashed = agent[idx].GetComponent<QAgent>().ConsumeWallCrashResetPending();
                if (ResetOnCollision && crashed)
                    reset_counter[idx] = 0.0f;

                // Also check if agent reached goal - should trigger reset too
                if (global_reset != 0.0f && reset_counter[idx] != 0.0f)
                    if (agent[idx].GetComponent<QAgent>().reached_goal() > 0.0f)
                        reset_counter[idx] = 0.0f;

                // if local reset - agent is ready but waiting for others
                if (reset_counter[idx] <= 0.0f && global_reset != 0.0f)
                {
                    // This agent has collided or reached goal, pause it and wait for global reset
                    if (reset_counter[idx] <= 0.0f && TimeToGoal[idx] == -1.0f)
                        TimeToGoal[idx] = Time.time - TimeStart[idx];

                    agent[idx].GetComponent<QAgent>().set_udp(new float[2] { 0.0f, 0.0f }, true);
                    send_local_reset = true;
                }
                // Global reset - ALL agents are ready, synchronous reset
                else if (global_reset == 0.0f)
                {
                    write_TimeToGoal(idx, TimeToGoal[idx]);

                    agent[idx].GetComponent<QAgent>().reset();

                    float[] data_out_float_reset = new float[2];
                    data_out_float_reset[0] = float.MaxValue; data_out_float_reset[1] = float.MaxValue;
                    byte[] data_out_reset = new byte[sizeof(float) * 2];
                    Buffer.BlockCopy(data_out_float_reset, 0, data_out_reset, 0, data_out_reset.Length);
                    socket[idx].SendTo(data_out_reset, sizeof(float) * 2, SocketFlags.None, Remote);

                    // Reset all counters for next episode
                    for (int reset_idx = 0; reset_idx < numOfWalkers; reset_idx++)
                        reset_counter[reset_idx] = trial_duration;

                    TimeStart[idx] = Time.time;
                    TimeToGoal[idx] = -1.0f;
                }
                // Normal operation - agent moving towards goal, decrement timer
                else
                {
                    reset_counter[idx] -= 1;
                    agent[idx].GetComponent<QAgent>().set_udp(motor_command, false);
                    TimeToGoal[idx] = -1.0f;
                }

                // sending state,reward
                List<float> state_reward;
                state_reward = agent[idx].GetComponent<QAgent>().get_udp();

                //Debug.Log(motor_command[1]+" "+state_reward[state_reward.Count-3]);

                float[] data_out_int = new float[(state_reward.Count + 1)];
                byte[] data_out = new byte[sizeof(float) * (state_reward.Count + 1)];

                data_out_int[0] = state_reward.Count;
                for (int idx2 = 0; idx2 < state_reward.Count; idx2++)
                    data_out_int[idx2 + 1] = state_reward[idx2];

                Buffer.BlockCopy(data_out_int, 0, data_out, 0, data_out.Length);
                socket[idx].SendTo(data_out, sizeof(float) * data_out_int.Length, SocketFlags.None, Remote);

                if (send_local_reset)
                {
                    float[] data_out_float_reset = new float[1];
                    data_out_float_reset[0] = float.MaxValue;
                    byte[] data_out_reset = new byte[sizeof(float)];
                    Buffer.BlockCopy(data_out_float_reset, 0, data_out_reset, 0, data_out_reset.Length);
                    socket[idx].SendTo(data_out_reset, sizeof(float), SocketFlags.None, Remote);
                }
            }
        }
        catch (Exception err)
        {
            Debug.Log(err.ToString() + " FixedUpdate unknown error: not receiving brain signal..");
        }
    }

    void write_TimeToGoal(int agentIdx, float t)
    {
        sr[agentIdx].WriteLine("{0}", t);
        sr[agentIdx].Flush();
    }

    public void GetScenarioGridDimensions(out float m, out float n)
    {
        switch (Scenario)
        {
            case ScenarioType.Nymble:
            case ScenarioType.NymbleMulti:
                m = Constants.NymbleGridM;
                n = Constants.NymbleGridN;
                trial_duration = Constants.TrialDurationNymble;
                break;
            case ScenarioType.NyaMatsalen:
			case ScenarioType.NyaMatsalenMulti:
				m = Constants.NymbleGridM;
                n = Constants.NymbleGridN;
				trial_duration = Constants.TrialDurationNyaMatsalen;
				break;
			case ScenarioType.Circle:
            case ScenarioType.CircleMulti:
            default:
                m = Constants.CircleGridM;
                n = Constants.CircleGridN;
                trial_duration = Constants.TrialDurationCircle;
                break;
        }
    }

    public void GenerateAgent()
    {
        for (int i = 0; i < numOfWalkers; i++)
            createSmartAgent(i);
    }
}
