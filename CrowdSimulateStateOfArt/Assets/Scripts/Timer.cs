using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Timer : MonoBehaviour {

    GameObject goalObject;
    float ellapsedTime;
    float currentTime;
    TimerManager timerManager;
	// Use this for initialization
	void Start () {
        ellapsedTime = 0;
        currentTime = Time.time;
        timerManager = GameObject.Find("TimerManager").GetComponent<TimerManager>();
        
        // Ensure Rigidbody is present for trigger collisions
        Rigidbody rb = GetComponentInParent<Rigidbody>();
        if (rb == null) {
            rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }
	}
	
	// Update is called once per frame
	void Update () {
		
	}

    public void setGoal(GameObject goal)
    {
        goalObject = goal;
    }

    void OnTriggerEnter(Collider col)
    {
        if (!col.gameObject)
        {
            return;
        }

        if (col.gameObject.name.StartsWith("goal"))
        {
            string agentName = gameObject.transform.parent != null ? gameObject.transform.parent.name : gameObject.name;
            if (col.gameObject == goalObject && agentName == goalObject.name.Substring(goalObject.name.LastIndexOf('l') + 1))
            {
                ellapsedTime = Time.time - currentTime;
                timerManager.AddTime(ellapsedTime);
            }
            return;
        }

        if (col.gameObject.tag == "pedestrian" || col.gameObject.tag == "wall")
        {
            timerManager.AddCollision();
        }
    }
}
