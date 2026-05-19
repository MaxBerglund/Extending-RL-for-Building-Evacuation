using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class TimerManager : MonoBehaviour {

    List<float> timeList = new List<float>();
    int numberOfCollision;
    int numberOfAgent;
    float averageCollision;
    bool done;

    public float maxTrialTime = 100f; // Added default timeout for trials
    
    // Static variables to track metrics across trials
    public static int trialCount = 0;
    public static float totalMeanTimeToExit = 0f;
    public static float totalSuccessPercentage = 0f;
    public static float totalFlowRate = 0f;
    public static float totalMeanCollisions = 0f;

	// Use this for initialization
	void Start () {
        numberOfCollision = 0;
        done = false;
        if (maxTrialTime <= 0f) maxTrialTime = 100f;
	}

    private void Update()
    {
        // Check if all agents finished OR max trial time is reached
        if(((timeList.Count == numberOfAgent && numberOfAgent != 0) || Time.timeSinceLevelLoad >= maxTrialTime) && !done)
        {
            done = true;
            
            float mean_time_to_exit = 0f;
            if (timeList.Count > 0)
            {
                foreach (var time in timeList)
                {
                    mean_time_to_exit += time;
                }
                mean_time_to_exit /= timeList.Count;
            }

            float successful_exit_percentage = numberOfAgent > 0 ? ((float)timeList.Count / numberOfAgent) * 100f : 0f;
            float flow_rate = Time.timeSinceLevelLoad > 0 ? timeList.Count / Time.timeSinceLevelLoad : 0f;
            float mean_collisions = numberOfAgent > 0 ? (float)numberOfCollision / numberOfAgent : 0f;
            trialCount++;
            
            Debug.Log("\n--- TESTING METRICS ---");
            Debug.Log("Trial metadata: " + timeList.Count + " / " + numberOfAgent + " agents finished in " + Time.timeSinceLevelLoad + " seconds with " + numberOfCollision + " collisions.");
            Debug.Log("Trial nr.: " + trialCount);
            Debug.Log("Mean time to exit: " + mean_time_to_exit);
            Debug.Log("Successful exit percentage: " + successful_exit_percentage + " %");
            Debug.Log("Flow rate: " + flow_rate);
            Debug.Log("Mean number of collisions: " + mean_collisions);
            Debug.Log("-----------------------");

            totalMeanTimeToExit += mean_time_to_exit;
            totalSuccessPercentage += successful_exit_percentage;
            totalFlowRate += flow_rate;
            totalMeanCollisions += mean_collisions;

            if (trialCount == 25)
            {
                Debug.Log("\n=== 25 TRIALS COMPLETED - AVERAGE METRICS ===");
                Debug.Log("Average Mean time to exit: " + (totalMeanTimeToExit / 25f));
                Debug.Log("Average Successful exit percentage: " + (totalSuccessPercentage / 25f) + " %");
                Debug.Log("Average Flow rate: " + (totalFlowRate / 25f));
                Debug.Log("Average Mean number of collisions: " + (totalMeanCollisions / 25f));
                Debug.Log("=============================================");
            }
            else if (trialCount < 25)
            {
                Debug.Log("Reloading scene for next trial...");
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            }
        }
    }

    public float StandardDeviation(List<float> timeList, float mean)
    {
        float SD = 0.0f;
        foreach (var time in timeList)
        {
            SD += (time-mean)* (time - mean);
        }
        if (timeList.Count <= 1) return 0f;
        SD /= (timeList.Count - 1);
        return Mathf.Sqrt(SD);
    }

    public void SetAgentCount(int num)
    {
        numberOfAgent = num;
    }

    public void AddTime(float time)
    {
        if (timeList.Count < numberOfAgent)
        {
            timeList.Add(time);
        }
                
    }

    public void AddCollision()
    {
        if(timeList.Count<numberOfAgent)
        {
            numberOfCollision += 1;
        }        
    }

}
