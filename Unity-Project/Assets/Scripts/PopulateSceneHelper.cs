using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.IO;
using UnityEngine.UI;
using System.Net.Sockets;
using System.Net;
using System;

public partial class PopulateScene
{
    void createSmartAgent(int index)
    {
        // Create a clone of the human prefab and set it up as an agent in the scene
        GameObject clone = GameObject.Instantiate(HumanPrefab);

        // Set the clone's name and add a Rigidbody component for physics interactions
        clone.name = "agent" + index.ToString();
        clone.AddComponent<Rigidbody>();

        // Set the agent's grid dimensions for pathfinding
        //GetScenarioGridDimensions(out float gridM, out float gridN);
        // MAX replacement for above line
		float gridM = 100f;
		float gridN = 100f;

        clone.GetComponent<QAgent>().SetGridDimensions(gridM, gridN);

        // Configure the agent's specific settings based on the scenario type
        Vector3 location = Vector3.zero;
        Quaternion pose = Quaternion.identity;

        switch (Scenario)
        {
            case ScenarioType.Nymble:
                ConfigureNymbleAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.NymbleMulti:
                ConfigureNymbleMultiAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.CircleMulti:
                ConfigureCircleMultiAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.Circle:
                ConfigureCircleAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.NarrowPassage:
                ConfigureNarrowPassageAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.Crossing:
                ConfigureCrossingAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.Photoshoot:
                ConfigurePhotoshootAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.Hallway:
                ConfigureHallwayAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.NyaMatsalen:
                ConfigureNyaMatsalenAgent(clone, index, out location, out pose);
                break;
            case ScenarioType.NyaMatsalenMulti:
                ConfigureNyaMatsalenMultiAgent(clone, index, out location, out pose);
                break;
        }

        // Apply common settings to the agent
        ApplyCommonAgentSettings(clone, index, location, pose);

        clone.GetComponent<QAgent>().RandomReset = RandomReset;
        clone.GetComponent<QAgent>().randomResetXMin = RandomResetXMin;
        clone.GetComponent<QAgent>().randomResetXMax = RandomResetXMax;
        clone.GetComponent<QAgent>().randomResetZMin = RandomResetZMin;
        clone.GetComponent<QAgent>().randomResetZMax = RandomResetZMax;
        clone.GetComponent<QAgent>().reset();

        // Optionally disable the agent's animator if animation is turned off
        if (AnimationOff)
            Destroy(clone.GetComponent<Animator>());

        // Add the agent to the scene's list of agents
        agent[index] = clone;
    }

    private void ApplyCommonAgentSettings(GameObject clone, int index, Vector3 location, Quaternion pose)
    {
        // Keep Unity-side slow/fast split aligned with MPI rank mapping in EmptyBrain.
        QAgent qAgent = clone.GetComponent<QAgent>();
        qAgent.isSlow =
            numOfWalkers > 0 &&
            (((long)(index + 1) * numOfSlowWalkers / numOfWalkers) != ((long)index * numOfSlowWalkers / numOfWalkers));

        if (UseSpeedGroupColors)
        {
            Color groupColor = qAgent.isSlow ? SlowWalkerColor : FastWalkerColor;
            SetAgentColor(clone, groupColor);
        }

        qAgent.setResetPose(location, pose);

        if (VizPlaceCell && index == 0)
            qAgent.vizPlaceCell = true;

        if (VizCollisionCells && index == 0)
            qAgent.vizCollisionCells = true;

        qAgent.turn_triangle_indicator(VizRewards);

        if (VizTrail)
            qAgent.VizTrail = true;
    }

    private void SetAgentColor(GameObject clone, Color color)
    {
        var renderer = clone.GetComponentInChildren<Renderer>();
        if (renderer != null)
            renderer.material.color = color;

        clone.GetComponent<QAgent>().setAgentColor(color);
    }

    private GameObject CreateGoal(PrimitiveType primitiveType, string name, Vector3 position, float scale, Color color)
    {
        GameObject goal = GameObject.CreatePrimitive(primitiveType);
        goal.name = name;
        goal.transform.position = position;
        goal.transform.localScale = new Vector3(scale, scale, scale);
        goal.GetComponent<Renderer>().material.color = color;
        return goal;
    }

    private Vector3 GetRandomSpawnLocation(float minX, float maxX, float minZ, float maxZ)
    {
        Vector3 randomLocation;
        do
        {
            randomLocation = new Vector3(UnityEngine.Random.Range(minX, maxX), 0, UnityEngine.Random.Range(minZ, maxZ));
        }
        while (Physics.CheckSphere(randomLocation, 0.5f));

        return randomLocation;
    }

    private void ConfigureNymbleAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color agentColor = Color.HSVToRGB((float)index / numOfWalkers, 1.0f, 1.0f);
        SetAgentColor(clone, agentColor);

        /* Random Spawn
        location = GetRandomSpawnLocation(-44f, 40f, -54f, 34f);
        pose = Quaternion.Euler(0.0f, UnityEngine.Random.Range(0f, 360f), 0.0f);
        */

        // Circle spawn
        float squareDist = 20f;
		location = new Vector3(
			Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * squareDist-20,
			0,
			Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * squareDist-12);
		pose = Quaternion.Euler(0.0f, -90.0f - 360.0f * index / numOfWalkers, 0.0f);

        // Rotating single goal selection
        Vector3 v_goal = Vector3.zero;
        switch (index % 8)
        {
            case 0:
                v_goal = new Vector3(60.5f, 0.5f, 6f);
                break;
            case 1:
                v_goal = new Vector3(59f, 0.5f, 0f);
                break;
            case 2:
                v_goal = new Vector3(51f, 0.5f, -30f);
                break;
            case 3:
                v_goal = new Vector3(46.5f, 0.5f, -46f);
                break;
            case 4:
                v_goal = new Vector3(-53f, 0.5f, -38f);
                break;
            case 5:
                v_goal = new Vector3(-73.5f, 0.5f, 5f);
                break;
            case 6:
                v_goal = new Vector3(-71.5f, 0.5f, -73f);
                break;
            case 7:
                v_goal = new Vector3(73f, 0.5f, 38f);
                break;
        }

        GameObject goal = CreateGoal(
            PrimitiveType.Sphere,
            "goal" + index.ToString(),
            v_goal,
            GoalSphereSize,
            agentColor);

        clone.GetComponent<QAgent>().setGoal(goal);
        clone.GetComponent<QAgent>().multipleGoals = false;
    }

    private void ConfigureNymbleMultiAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color agentColor = Color.HSVToRGB((float)index / numOfWalkers, 1.0f, 1.0f);
        SetAgentColor(clone, agentColor);

        /* Random Spawn
        location = GetRandomSpawnLocation(-44f, 40f, -54f, 34f);
        pose = Quaternion.Euler(0.0f, UnityEngine.Random.Range(0f, 360f), 0.0f);
        */

        // Circle spawn
        float squareDist = 20f;
		location = new Vector3(
			Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * squareDist-20,
			0,
			Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * squareDist-12);
		pose = Quaternion.Euler(0.0f, -90.0f - 360.0f * index / numOfWalkers, 0.0f);

        List<Vector3> goalPositions = new List<Vector3>
        {
            new Vector3(73f, 0.5f, 38f),
            new Vector3(60.5f, 0.5f, 6f),
            new Vector3(59f, 0.5f, 0f),
            new Vector3(51f, 0.5f, -30f),
            new Vector3(46.5f, 0.5f, -46f),
            new Vector3(-71.5f, 0.5f, -73f),
            new Vector3(-53f, 0.5f, -38f),
            new Vector3(-73.5f, 0.5f, 5f)
        };

        List<GameObject> goals = new List<GameObject>();
        for (int i = 0; i < goalPositions.Count; i++)
        {
            goals.Add(CreateGoal(
                PrimitiveType.Sphere,
                "goal" + index.ToString() + "_" + i.ToString(),
                goalPositions[i],
                GoalSphereSize,
                agentColor));
        }

        clone.GetComponent<QAgent>().setGoals(goals);
        clone.GetComponent<QAgent>().multipleGoals = true;
    }

    private void ConfigureCircleMultiAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color agentColor = Color.HSVToRGB((float)index / numOfWalkers, 1.0f, 1.0f);
        SetAgentColor(clone, agentColor);

        float spawnRadius = 10.0f;
        float goalRadius = spawnRadius + 10.0f;

        location = new Vector3(
            Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * spawnRadius,
            0,
            Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * spawnRadius);

        pose = Quaternion.Euler(0.0f, -90.0f - 360.0f * index / numOfWalkers, 0.0f);

        List<GameObject> goals = new List<GameObject>();
        for (int goalIdx = 0; goalIdx < 3; goalIdx++)
        {
            float angle = (2.0f * Mathf.PI / 3.0f) * goalIdx;
            goals.Add(CreateGoal(
                PrimitiveType.Sphere,
                "goal" + index.ToString() + "_" + goalIdx.ToString(),
                new Vector3(Mathf.Cos(angle) * goalRadius, 0.5f, Mathf.Sin(angle) * goalRadius),
                GoalSphereSize,
                agentColor));
        }

        clone.GetComponent<QAgent>().setGoals(goals);
        clone.GetComponent<QAgent>().multipleGoals = true;
    }

    private void ConfigureCircleAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color agentColor = Color.HSVToRGB((float)index / numOfWalkers, 1.0f, 1.0f);
        SetAgentColor(clone, agentColor);

        float squareDist = 10f;

        location = new Vector3(
            Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * squareDist,
            0,
            Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * squareDist);

        pose = Quaternion.Euler(0.0f, -90.0f - 360.0f * index / numOfWalkers, 0.0f);

        GameObject goal = CreateGoal(
            PrimitiveType.Sphere,
            "goal" + index.ToString(),
            new Vector3(-Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * squareDist, 0.5f, -Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * squareDist),
            GoalSphereSize,
            agentColor);

        clone.GetComponent<QAgent>().setGoal(goal);
        clone.GetComponent<QAgent>().multipleGoals = false;
    }

    private void ConfigureNarrowPassageAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        int group = index / 4;
        int square = 2;
        float size = 3.0f;
        int indexInGroup = index % 4;

        Color ourColor = Color.black;
        Vector3 goalPosition = Vector3.zero;

        location = Vector3.zero;
        pose = Quaternion.identity;

        switch (group)
        {
            case 0:
                ourColor = new Color(0.0f, 0.0f, 1.0f);
                location = new Vector3(10.0f + size * (indexInGroup % square), 0, 10.0f + size * (indexInGroup / square));
                goalPosition = new Vector3(-10.0f - size * (indexInGroup % square), 0.0F, -10.0f - size * (indexInGroup / square));
                break;
            case 1:
                ourColor = new Color(0.0f, 1.0f, 0.0f);
                location = new Vector3(-10.0f - size * (indexInGroup % square), 0, 10.0f + size * (indexInGroup / square));
                goalPosition = new Vector3(10.0f + size * (indexInGroup % square), 0.0F, -10.0f - size * (indexInGroup / square));
                break;
            case 2:
                ourColor = new Color(1.0f, 0.0f, 0.0f);
                location = new Vector3(10.0f + size * (indexInGroup % square), 0, -10.0f - size * (indexInGroup / square));
                goalPosition = new Vector3(-10.0f - size * (indexInGroup % square), 0.0F, 10.0f + size * (indexInGroup / square));
                break;
            case 3:
                ourColor = new Color(1.0f, 0.0f, 1.0f);
                location = new Vector3(-10.0f - size * (indexInGroup % square), 0, -10.0f - size * (indexInGroup / square));
                goalPosition = new Vector3(10.0f + size * (indexInGroup % square), 0.0F, 10.0f + size * (indexInGroup / square));
                break;
        }

        SetAgentColor(clone, ourColor);

        GameObject goal = CreateGoal(
            PrimitiveType.Cube,
            "goal" + index.ToString(),
            goalPosition,
            2.0f,
            ourColor);

        clone.GetComponent<QAgent>().setGoal(goal);
    }

    private void ConfigureCrossingAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color ourColor = Color.black;
        location = Vector3.zero;
        pose = Quaternion.identity;

        switch (index / 8)
        {
            case 0:
                ourColor = new Color(0.0f, 0.5f, 1.0f);
                pose = Quaternion.Euler(0.0f, 90.0f, 0.0f);
                break;
            case 1:
                ourColor = new Color(1.0f, 0.5f, 0.0f);
                pose = Quaternion.Euler(0.0f, 0.0f, 0.0f);
                break;
        }

        Vector3 goalPosition = Vector3.zero;

        switch (index)
        {
            case 0:
                location = new Vector3(-17.5f, 0.0f, -2.625f);
                goalPosition = new Vector3(17.5f, 0.0f, -2.625f);
                break;
            case 1:
                location = new Vector3(-17.5f, 0.0f, -2.625f + 1.75f);
                goalPosition = new Vector3(17.5f, 0.0f, -2.625f + 1.75f);
                break;
            case 2:
                location = new Vector3(-17.5f, 0.0f, -2.625f + 1.75f * 2);
                goalPosition = new Vector3(17.5f, 0.0f, -2.625f + 1.75f * 2);
                break;
            case 3:
                location = new Vector3(-17.5f, 0.0f, -2.625f + 1.75f * 3);
                goalPosition = new Vector3(17.5f, 0.0f, -2.625f + 1.75f * 3);
                break;
            case 4:
                location = new Vector3(-17.5f + 1.75f, 0.0f, -2.625f);
                goalPosition = new Vector3(17.5f - 1.75f, 0.0f, -2.625f);
                break;
            case 5:
                location = new Vector3(-17.5f + 1.75f, 0.0f, -2.625f + 1.75f);
                goalPosition = new Vector3(17.5f - 1.75f, 0.0f, -2.625f + 1.75f);
                break;
            case 6:
                location = new Vector3(-17.5f + 1.75f, 0.0f, -2.625f + 1.75f * 2);
                goalPosition = new Vector3(17.5f - 1.75f, 0.0f, -2.625f + 1.75f * 2);
                break;
            case 7:
                location = new Vector3(-17.5f + 1.75f, 0.0f, -2.625f + 1.75f * 3);
                goalPosition = new Vector3(17.5f - 1.75f, 0.0f, -2.625f + 1.75f * 3);
                break;
            case 8:
                location = new Vector3(2.625f, 0.0f, -17.5f);
                goalPosition = new Vector3(2.625f, 0.0f, 17.5f);
                break;
            case 9:
                location = new Vector3(2.625f - 1.75f, 0.0f, -17.5f);
                goalPosition = new Vector3(2.625f - 1.75f, 0.0f, 17.5f);
                break;
            case 10:
                location = new Vector3(2.625f - 1.75f * 2, 0.0f, -17.5f);
                goalPosition = new Vector3(2.625f - 1.75f * 2, 0.0f, 17.5f);
                break;
            case 11:
                location = new Vector3(2.625f - 1.75f * 3, 0.0f, -17.5f);
                goalPosition = new Vector3(2.625f - 1.75f * 3, 0.0f, 17.5f);
                break;
            case 12:
                location = new Vector3(2.625f, 0.0f, -17.5f - 1.75f);
                goalPosition = new Vector3(2.625f, 0.0f, 17.5f + 1.75f);
                break;
            case 13:
                location = new Vector3(2.625f - 1.75f, 0.0f, -17.5f - 1.75f);
                goalPosition = new Vector3(2.625f - 1.75f, 0.0f, 17.5f + 1.75f);
                break;
            case 14:
                location = new Vector3(2.625f - 1.75f * 2, 0.0f, -17.5f - 1.75f);
                goalPosition = new Vector3(2.625f - 1.75f * 2, 0.0f, 17.5f + 1.75f);
                break;
            case 15:
                location = new Vector3(2.625f - 1.75f * 3, 0.0f, -17.5f - 1.75f);
                goalPosition = new Vector3(2.625f - 1.75f * 3, 0.0f, 17.5f + 1.75f);
                break;
        }

        SetAgentColor(clone, ourColor);

        GameObject goal = CreateGoal(
            PrimitiveType.Cube,
            "goal" + index.ToString(),
            goalPosition,
            1.0f,
            ourColor);

        clone.GetComponent<QAgent>().setGoal(goal);
    }

    private void ConfigurePhotoshootAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color ourColor = Color.black;
        location = Vector3.zero;
        pose = Quaternion.identity;

        switch (index)
        {
            case 0:
                ourColor = new Color(0.5f, 0.5f, 0.5f);
                location = new Vector3(6.0f, 0.0f, 4.0f);
                break;
            case 1:
                ourColor = new Color(0.5f, 0.5f, 0.5f);
                location = new Vector3(4.0f, 0.0f, 1.0f);
                break;
            case 2:
                ourColor = new Color(1.0f, 0.0f, 0.0f);
                location = new Vector3(-1.0f, 0.0f, 4.0f);
                break;
            case 3:
                ourColor = new Color(0.5f, 0.5f, 0.5f);
                location = new Vector3(3.0f, 0.0f, -3.0f);
                break;
            case 4:
                ourColor = new Color(0.5f, 0.5f, 0.5f);
                location = new Vector3(2.0f, 0.0f, 7.0f);
                break;
        }

        SetAgentColor(clone, ourColor);

        pose = Quaternion.Euler(0.0f, UnityEngine.Random.Range(0, 360), 0.0f);

        float squareDist = 10f;
        GameObject goal = CreateGoal(
            PrimitiveType.Sphere,
            "goal" + index.ToString(),
            new Vector3(-Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * squareDist, 0.5F, -Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * squareDist),
            2.0f,
            ourColor);

        clone.GetComponent<QAgent>().setGoal(goal);
    }

    private void ConfigureHallwayAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        location = Vector3.zero;
        pose = Quaternion.identity;

        Color agentColor;
        Vector3 goalPosition;

        if (index % 2 == 0)
        {
            agentColor = new Color(0.0f, 0.5f, 1.0f);
            location = new Vector3(2.5f + (index - numOfWalkers / 2) * 3.0f, 0, 10);
            pose = Quaternion.Euler(0.0f, 0.0f, 0.0f);
            goalPosition = new Vector3(2.5f + (index - numOfWalkers / 2) * 3.0f, 0.0F, -15);
        }
        else
        {
            agentColor = new Color(1.0f, 0.5f, 0.0f);
            location = new Vector3(2.5f + (index - numOfWalkers / 2 - 1.0f) * 3.0f, 0, -15);
            pose = Quaternion.Euler(0.0f, 180.0f, 0.0f);
            goalPosition = new Vector3(2.5f + (index - numOfWalkers / 2 - 1.0f) * 3.0f, 0.0F, 10);
        }

        SetAgentColor(clone, agentColor);

        GameObject goal = CreateGoal(
            PrimitiveType.Cube,
            "goal" + index.ToString(),
            goalPosition,
            1.0f,
            agentColor);

        clone.GetComponent<QAgent>().setGoal(goal);
    }

    private void ConfigureNyaMatsalenAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color agentColor = Color.HSVToRGB((float)index / numOfWalkers, 1.0f, 1.0f);
        SetAgentColor(clone, agentColor);

        /* Random Spawn
        location = GetRandomSpawnLocation(-44f, 40f, -54f, 34f);
        pose = Quaternion.Euler(0.0f, UnityEngine.Random.Range(0f, 360f), 0.0f);
        */

        // Circle spawn
        float squareDist = 20f;
		location = new Vector3(
			Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * squareDist-20,
			0,
			Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * squareDist-12);
		pose = Quaternion.Euler(0.0f, -90.0f - 360.0f * index / numOfWalkers, 0.0f);

        // Rotating single goal selection
        Vector3 v_goal = Vector3.zero;
        switch (index % 6)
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

        GameObject goal = CreateGoal(
            PrimitiveType.Sphere,
            "goal" + index.ToString(),
            v_goal,
            GoalSphereSize,
            agentColor);

        clone.GetComponent<QAgent>().setGoal(goal);
        clone.GetComponent<QAgent>().multipleGoals = false;
    }

    private void ConfigureNyaMatsalenMultiAgent(GameObject clone, int index, out Vector3 location, out Quaternion pose)
    {
        Color agentColor = Color.HSVToRGB((float)index / numOfWalkers, 1.0f, 1.0f);
        SetAgentColor(clone, agentColor);

        /* Random Spawn
        location = GetRandomSpawnLocation(-44f, 40f, -54f, 34f);
        pose = Quaternion.Euler(0.0f, UnityEngine.Random.Range(0f, 360f), 0.0f);
        */

        // Circle spawn
        float squareDist = 20f;
		location = new Vector3(
			Mathf.Cos(2 * Mathf.PI * index / numOfWalkers) * squareDist-20,
			0,
			Mathf.Sin(2 * Mathf.PI * index / numOfWalkers) * squareDist-12);
		pose = Quaternion.Euler(0.0f, -90.0f - 360.0f * index / numOfWalkers, 0.0f);

        List<Vector3> goalPositions = new List<Vector3>
        {
            new Vector3(13f, 0.5f, 4f),
            new Vector3(2f, 0.5f, 12.5f),
            new Vector3(-17f, 0.5f, 12.5f),
            new Vector3(-36f, 0.5f, 12.5f),
            new Vector3(-53f, 0.5f, 9f),
            new Vector3(0f, 0.5f, -36f)
        };

        List<GameObject> goals = new List<GameObject>();
        for (int i = 0; i < goalPositions.Count; i++)
        {
            goals.Add(CreateGoal(
                PrimitiveType.Sphere,
                "goal" + index.ToString() + "_" + i.ToString(),
                goalPositions[i],
                GoalSphereSize,
                agentColor));
        }

        clone.GetComponent<QAgent>().setGoals(goals);
        clone.GetComponent<QAgent>().multipleGoals = true;
    }
}
