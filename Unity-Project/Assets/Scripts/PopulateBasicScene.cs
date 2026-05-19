using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.IO;
using UnityEngine.UI;
using System.Net.Sockets;
using System.Net;
using System;

public class PopulateBasicScene : MonoBehaviour
{
    public int numOfWalkers;

    [SerializeField]
    public bool ResetOnCollision = true;

    [SerializeField]
    bool Learning;

    [SerializeField]
    bool SlowMotion = false;

    [SerializeField]
    bool CameraOn = true;

    [SerializeField]
    bool RandomReset;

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
    
    void Awake()
    {
        agent = new GameObject[numOfWalkers];

        GenerateAgent();
    }

    // Use this for initialization
    void Start()
    {
        Application.targetFrameRate = -1; // -1 = Kör så snabbt du bara kan, obegränsat!
        Time.fixedDeltaTime = time_per_update;
        Application.runInBackground = true;
        
#if UNITY_EDITOR
        Time.timeScale = 30f;            // Inuti Editorn tillåter Unity max 100
        if (SlowMotion) {
            Time.timeScale = 1f;
        }
#else
        Time.timeScale = 60f;            // När vi bygger (.app/.exe) släpps spärren!
#endif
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
	    if (!System.IO.Directory.Exists(dataPath)) {
	        System.IO.Directory.CreateDirectory(dataPath);
	    }
	    sr[idx] = File.CreateText(System.IO.Path.Combine(dataPath, "TimeToGoal"+idx+".log"));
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

    // FixedUpdate is called every 
    void FixedUpdate()
    {
        IPEndPoint sender;
        EndPoint Remote;

        if (agent.Length<numOfWalkers)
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
                agent[idx].GetComponent<QAgent>().set_udp(new float[2]{0.0f,0.0f}, true);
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
                sender = new IPEndPoint(IPAddress.Any, PORT+idx);
                Remote = (EndPoint)(sender);

                // receive action
                byte[] data_in = new byte[256];
		float[] motor_command = new float[2];

                socket[idx].ReceiveFrom(data_in, 2*sizeof(float), 0, ref Remote);
		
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
		    if(reset_counter[idx]<=0.0f && TimeToGoal[idx]==-1.0f)
			TimeToGoal[idx] = Time.time - TimeStart[idx];
		    
                    agent[idx].GetComponent<QAgent>().set_udp(new float[2]{0.0f,0.0f}, true);
                    send_local_reset = true;
                }
                // Global reset - ALL agents are ready, synchronous reset
                else if (global_reset == 0.0f)
                {
		    write_TimeToGoal(idx,TimeToGoal[idx]);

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
	sr[agentIdx].WriteLine ("{0}", t);
	sr[agentIdx].Flush(); 
    }

    void createSmartAgent(int index)
    {
        GameObject clone = GameObject.Instantiate(HumanPrefab);

        clone.name = "agent" + index.ToString();
        //clone.GetComponent<QAgent>().setDummyAgentPrefab(agentPrefab);
        clone.AddComponent<Rigidbody>();

        // agent pose
        Vector3 location = new Vector3(0, 0, 0);
        Quaternion pose = Quaternion.identity;
        GameObject goal;
        List<GameObject> goals = new List<GameObject>();
        List<Vector3> goalPositions = new List<Vector3>();

        float square_dist = 10f;

        string SCENARIO =  "circle";

        if (SCENARIO == "circle")
        {
            goal = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            goal.name = "goal" + index.ToString();

            // Create a unique, vibrant color for each agent using HSV
            Color agentColor = Color.HSVToRGB((float)index / numOfWalkers, 1.0f, 1.0f);

            var renderer = clone.GetComponentInChildren<Renderer>();
            if (renderer != null) renderer.material.color = agentColor;
	    
	        clone.GetComponent<QAgent>().setAgentColor(agentColor);

            location = new Vector3(Mathf.Cos(2*Mathf.PI*index/numOfWalkers)*square_dist, 0, Mathf.Sin(2*Mathf.PI*index/numOfWalkers)*square_dist);
	        pose = Quaternion.Euler(0.0f, -90.0f-360.0f*index/numOfWalkers, 0.0f); 
            //pose = Quaternion.LookRotation((new Vector3(0f, 0f, 0f) - location).normalized, Vector3.up); // MAX: For initial orientation towards the center of the circle

            goal.transform.position = new Vector3(-Mathf.Cos(2*Mathf.PI*index/numOfWalkers)*square_dist, 0.5F, -Mathf.Sin(2*Mathf.PI*index/numOfWalkers)*square_dist);
            goal.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            goal.GetComponent<Renderer>().material.color = agentColor;

            clone.GetComponent<QAgent>().setGoal(goal);
        }


        clone.GetComponent<QAgent>().setResetPose(location, pose);

        // draw PlaceCells state
        if (VizPlaceCell && index==0)
            clone.GetComponent<QAgent>().vizPlaceCell = true;

        // draw sector state
        if (VizCollisionCells && index == 0)
	    clone.GetComponent<QAgent>().vizCollisionCells = true;

        // draw indicator reward
        if (!VizRewards)
            clone.GetComponent<QAgent>().turn_triangle_indicator(false);
        else
            clone.GetComponent<QAgent>().turn_triangle_indicator(true);

	if(VizTrail)
            clone.GetComponent<QAgent>().VizTrail = true;

        // set time-scale
        /*if (Learning)
            clone.GetComponent<QAgent>().setTimeScale(LearningTimeScale);
        else
            clone.GetComponent<QAgent>().setTimeScale(1.0f);
	    */
	
        // set timing details
        clone.GetComponent<QAgent>().RandomReset = RandomReset;
        clone.GetComponent<QAgent>().reset();

        // animation
        if (AnimationOff) Destroy(clone.GetComponent<Animator>());

        agent[index] = clone;
    }

    void GenerateAgent()
    {
        for (int i=0; i < numOfWalkers; i++)
            createSmartAgent(i);

	for (int i=0; i < numOfWalkers; i++)
	    agent[i].GetComponent<QAgent>().set_parent_array(agent);
    }
}
