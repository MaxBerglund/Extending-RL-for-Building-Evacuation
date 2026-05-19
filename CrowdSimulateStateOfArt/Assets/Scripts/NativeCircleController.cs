using UnityEngine;
using System.Collections.Generic;
public class NativeCircleController : MonoBehaviour {
    
    public GameObject agentPrefab; // Assign your Zombie or QAgent prefab here
    public int agentCount = 20;
    public float circleRadius = 13f;
    private string scenario = "NyaMatsalen"; // "Circle";
    void Start() {
        Application.runInBackground = true;
        // Initialize the tracking manager
        TimerManager timeManager = GameObject.Find("TimerManager").GetComponent<TimerManager>();
        timeManager.SetAgentCount(agentCount);
        for (int i = 0; i < agentCount; i++) {
            // 1. Calculate positions on a circle
            float angle = 2 * Mathf.PI * i / agentCount;
            Vector3 pos = Vector3.zero;
            if (scenario == "Circle") {
                pos = new Vector3(Mathf.Cos(angle) * circleRadius, 0, Mathf.Sin(angle) * circleRadius);
            } else if (scenario == "NyaMatsalen") {
                pos = new Vector3(Mathf.Cos(angle) * circleRadius, 0, Mathf.Sin(angle) * circleRadius);
                pos += new Vector3(-20f, 0f, -12f); // Shift the circle to fit the NyaMatsalen layout
            }
            //Vector3 goalPos = new Vector3(-pos.x, 0.5f, -pos.z); // Opposite side of the circle
            // 2. Instantiate agent and set required naming for TimerManager
            GameObject o = Instantiate(agentPrefab, pos, Quaternion.Euler(0.0f, Random.Range(0, 360), 0.0f));
            o.name = i.ToString(); // Timer.cs requires the parent to be named the ID
            o.tag = "pedestrian";  // Timer.cs checks this tag for collisions
            // 3. Ensure the Timer component exists on a child object (Timer.cs requires this hierarchy)
            Timer timer = o.GetComponentInChildren<Timer>();
            if (timer == null) {
                GameObject timerChild = new GameObject("TimerChild");
                timerChild.transform.parent = o.transform;
                timerChild.transform.localPosition = Vector3.zero;
                SphereCollider col = timerChild.AddComponent<SphereCollider>();
                col.isTrigger = true;
                col.radius = 0.5f; 
                timer = timerChild.AddComponent<Timer>();
            }
            if (scenario == "Circle") {
                GameObject goal = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                goal.GetComponent<Collider>().isTrigger = true;
                goal.name = "goal" + i.ToString(); // Timer.cs requires the goal to be named "goal" + ID
                goal.transform.position = new Vector3(-pos.x, 0.5f, -pos.z); // Opposite side of the circle;
                goal.transform.localScale = new Vector3(2.0f, 2.0f, 2.0f);
                // Goal must be a trigger for the Timer child to detect it
                timer.setGoal(goal);
            } else if (scenario == "NyaMatsalen") {
                GameObject goal = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                goal.GetComponent<Collider>().isTrigger = true;
                goal.name = "goal" + i.ToString(); // Timer.cs requires the goal to be named "goal" + ID
                
                Vector3 v_goal = Vector3.zero;
                switch (i % 6)
                {
                    case 0:
                        v_goal = new Vector3(13f, 0.5f, 4f);
                        break;
                    case 1:
                        v_goal = new Vector3(2f, 0.5f, 12.5f);
                        break;
                    case 2:
                        v_goal = new Vector3(-17f, 0.5f, 12.5f);
                        break;
                    case 3:
                        v_goal = new Vector3(-36f, 0.5f, 12.5f);
                        break;
                    case 4:
                        v_goal = new Vector3(-53f, 0.5f, 9f);
                        break;
                    case 5:
                        v_goal = new Vector3(0f, 0.5f, -36f);
                        break;
                }
                
                goal.transform.position = v_goal;
                goal.transform.localScale = new Vector3(2.0f, 2.0f, 2.0f);
                // Goal must be a trigger for the Timer child to detect it
                timer.setGoal(goal);
            }
        }
    }
}
