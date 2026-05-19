using UnityEngine;
using System;
using System.Collections.Generic;

public partial class QAgent
{
    public List<float> get_udp()
    {
        List<float> udp_out = new List<float>();
        float terminalGoalEvent = reached_goal() > 0.0f ? 1.0f : 0.0f;

        List<float> allo_state = get_features_allocentric();
        udp_out.Add(allo_state.Count / 2);
        udp_out.AddRange(allo_state);

        List<float> ego_state = get_features_egocentric();
        udp_out.Add(ego_state.Count / 2);
        udp_out.AddRange(ego_state);

        udp_out.Add(get_reward_goal());
        udp_out.Add(get_reward_collision());
        udp_out.Add(terminalGoalEvent);
        udp_out.Add(transform.localEulerAngles.y); //heading direction

        return udp_out;
    }

    public Vector3 get_velocity()
    {
        return current_velocity;
    }

    /* --------------------- 
       castray
    --------------------- */
    List<float> cast_ray_simple()
    {
        List<float> phi = new List<float>();

        // reset states
        for (int sector = 0; sector < num_sector * 2; sector++)
            for (int disc = 0; disc < num_disc; disc++)
                collisioncell[sector * num_disc + disc, 4] = 0.0f;

        // check all agents that are close worth including
        float sqrTolerance = 4.0f * disc_radii[disc_radii.Length - 1] * disc_radii[disc_radii.Length - 1];

        for (int idx = 0; idx < _agents.Length; idx++)
        {
            Vector3 agent2obs = transform.position - _agents[idx].transform.position;
            if (_agents[idx] != this.gameObject && agent2obs.sqrMagnitude < sqrTolerance)
            {
                float sqrDistanceMin = 10000.0f; // TEMP
                int cc_idxMin = 0;

                Vector3 velocity_relative = _agents[idx].gameObject.GetComponent<QAgent>().get_velocity() - get_velocity();

                // Map angle to discrete direction bin [0, num_relvel-1]
                int relvel_idx = Mathf.Clamp(Mathf.FloorToInt(num_relvel * Vector3.Angle(velocity_relative, transform.forward) / 360.0f), 0, num_relvel - 1);

                for (int sector = 0; sector < num_sector * 2; sector++)
                {
                    for (int disc = 0; disc < num_disc; disc++)
                    {
                        int cc_idx = sector * num_disc + disc;

                        Vector3 cc_vect = transform.rotation * new Vector3(collisioncell[cc_idx, 1], 0, collisioncell[cc_idx, 0]);
                        Vector3 cc2obs_cart = transform.position - _agents[idx].transform.position + cc_vect;
                        Vector2 cc2obs_polar = new Vector2(cc2obs_cart.magnitude, Mathf.Atan2(cc2obs_cart[0], cc2obs_cart[2]));

                        float sqrDistance = (cc2obs_polar[0] * cc2obs_polar[0] / collisioncell[cc_idx, 2] / collisioncell[cc_idx, 2] +
                                     cc2obs_polar[1] * cc2obs_polar[1] / collisioncell[cc_idx, 3] / collisioncell[cc_idx, 3]);

                        // CONTINUOUS (matches paper: Gaussian-weighted features)
                        // Compute activation based on distance (closer = higher value, ~1 at distance 0)
                        float activation = Mathf.Exp(-0.5f * sqrDistance);

                        // Keep only the strongest activation seen for this cell
                        if (activation > collisioncell[cc_idx, 4])
                        {
                            // Store activation strength (how close the object is)
                            collisioncell[cc_idx, 4] = activation;

                            // Store direction index of this strongest contributor
                            collisioncell[cc_idx, 5] = relvel_idx;
                        }
                    }
                }
            }
        }

        for (int sector = 0; sector < num_sector * 2; sector++)
            for (int disc = 0; disc < num_disc; disc++)
            {
                int cc_idx = sector * num_disc + disc;

                if (collisioncell[cc_idx, 4] > 0.05f)
                {
                    phi.Add(collisioncell[cc_idx, 5] * (num_sector * 2 * num_disc) + cc_idx);
                    phi.Add(collisioncell[cc_idx, 4]);
                }
            }

        if (vizCollisionCells)
            for (int sector = 0; sector < num_sector * 2; sector++)
                for (int disc = 0; disc < num_disc; disc++)
                    if (ellipseCollisionCell[sector * num_disc + disc] != null)
                        ellipseCollisionCell[sector * num_disc + disc].UpdateMeshColor
                        (new Color(0.0f, 1.0f, 0.0f, collisioncell[sector * num_disc + disc, 4]));

        return phi;
    }

    /* --------------------- 
       castray
    --------------------- */

    // This is the more accurate but computationally expensive version of cast_ray, which uses Unity's raycasting to detect collisions with other agents and walls. 
    // It checks for all hits along rays cast in different directions around the agent, and updates the collision cells based on the closest hit in each cell. 
    // The simple_cast_ray method, on the other hand, only checks for nearby agents based on their positions and does not use raycasting, which can lead to less accurate detection of collisions.
    List<float> cast_ray()
    {
        List<float> phi = new List<float>();

        // cast a ray around the agent 
        RaycastHit[] hits;

        float ray_length = disc_radii[num_disc - 1];

        // reset states
        for (int sector = 0; sector < num_sector * 2; sector++)
            for (int disc = 0; disc < num_disc; disc++)
                collisioncell[sector * num_disc + disc, 4] = 0.0f;

        // each ray around the agent (with some angle)
        for (float ray_angle = Mathf.Min(sector_angles); ray_angle <= Mathf.Max(sector_angles); ray_angle += RAYCAST_INTERVAL)
        {
            Vector3 ray_origin = AGENT_HEIGHT * Vector3.up + transform.position; // set origin of ray near the eye of agent
            Vector3 ray_vector = Quaternion.AngleAxis(ray_angle * Mathf.Rad2Deg, Vector3.up) * transform.forward; //set ray vector with iterant angle (convert radians to degrees)
            hits = Physics.RaycastAll(ray_origin, ray_vector, ray_length); //find raycast hit	

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            // each hit of a ray (closest first)
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                Vector3 velocity_obstacle;

                if (hits[i].collider.gameObject.tag == "pedestrian" && hits[i].collider.gameObject != this.gameObject) // if not another agent
                    velocity_obstacle = hits[i].collider.gameObject.GetComponent<QAgent>().get_velocity();
                else if (hits[i].collider.gameObject.tag == "wall")
                    velocity_obstacle = Vector3.zero;
                else
                    continue;

                float sqrDistanceMin = 10000.0f; // TEMP
                int cc_idxMin = 0;

                Vector3 velocity_relative = velocity_obstacle - get_velocity();

                int relvel_idx = Mathf.Clamp(Mathf.FloorToInt(num_relvel * Vector3.Angle(velocity_relative, transform.forward) / 360.0f), 0, num_relvel - 1);

                for (int sector = 0; sector < num_sector * 2; sector++)
                {
                    for (int disc = 0; disc < num_disc; disc++)
                    {
                        int cc_idx = sector * num_disc + disc;

                        Vector3 cc_vect = transform.rotation * new Vector3(collisioncell[cc_idx, 1], 0, collisioncell[cc_idx, 0]);
                        Vector3 cc2obs_cart = transform.position - hits[i].collider.gameObject.transform.position + cc_vect;
                        Vector2 cc2obs_polar = new Vector2(cc2obs_cart.magnitude, Mathf.Atan2(cc2obs_cart[0], cc2obs_cart[2]));

                        float sqrDistance = (cc2obs_polar[0] * cc2obs_polar[0] / collisioncell[cc_idx, 2] / collisioncell[cc_idx, 2] +
                                     cc2obs_polar[1] * cc2obs_polar[1] / collisioncell[cc_idx, 3] / collisioncell[cc_idx, 3]);

                        // CONTINUOUS (matches paper: Gaussian-weighted features)
                        float activation = Mathf.Exp(-0.5f * sqrDistance);
                        if (activation > collisioncell[cc_idx, 4])
                        {
                            collisioncell[cc_idx, 4] = activation;
                            collisioncell[cc_idx, 5] = relvel_idx;
                        }
                    }
                }

            }
        }

        for (int sector = 0; sector < num_sector * 2; sector++)
            for (int disc = 0; disc < num_disc; disc++)
            {
                int cc_idx = sector * num_disc + disc;

                if (collisioncell[cc_idx, 4] > 0.05f)
                {
                    phi.Add(collisioncell[cc_idx, 5] * (num_sector * 2 * num_disc) + cc_idx);
                    phi.Add(collisioncell[cc_idx, 4]);
                }
            }

        if (vizCollisionCells)
            for (int sector = 0; sector < num_sector * 2; sector++)
                for (int disc = 0; disc < num_disc; disc++)
                    ellipseCollisionCell[sector * num_disc + disc].UpdateMeshColor
                    (new Color(0.0f, 1.0f, 0.0f, collisioncell[sector * num_disc + disc, 4]));

        return phi;
    }

    /* --------------------- 
       hippocampus place-cell
    --------------------- */
    void simulate_hippocampus()
    {
        for (int pc_idx = 0; pc_idx < NUM_PC; pc_idx++)
        {
            float dis1 = transform.position.x - placecell[pc_idx, 0];
            float dis2 = transform.position.z - placecell[pc_idx, 1];
            placecell[pc_idx, 2] = Mathf.Round(Mathf.Exp(-(dis1 * dis1 + dis2 * dis2) / 2 / pc_sigma / pc_sigma) * 100) / 100;

            if (vizPlaceCell && circlePlaceCell[pc_idx] != null) circlePlaceCell[pc_idx].UpdateMeshColor(new Color(0.0f, 1.0f, 0.0f, placecell[pc_idx, 2]));

        }
    }

    // is the agent at the end of arena
    bool at_edge(Vector3 position)
    {
        float closest_x = -1.0f, closest_y = -1.0f, closest_dist = -1.0f; int pc_idx = 0;

        for (float x = 0.0f; x < M; x++)
        {
            for (float y = 0.0f; y < N; y++)
            {
                float dist1 = position.x - placecell[pc_idx, 0];
                float dist2 = position.z - placecell[pc_idx, 1];
                float dist = Mathf.Round(Mathf.Exp(-(dist1 * dist1 + dist2 * dist2) / 2 / pc_sigma / pc_sigma) * 100) / 100;

                if (dist > closest_dist)
                {
                    closest_x = x; closest_y = y; closest_dist = dist;
                }
                pc_idx++;
            }
        }
        if (closest_x == 0 || closest_x == M - 1 || closest_y == 0 || closest_y == N - 1)
            return true;
        else
            return false;
    }

    List<float> code_placecells()
    {
        List<float> phi = new List<float>();

        for (int pc_idx = 0; pc_idx < NUM_PC; pc_idx++)
        {
            if (placecell[pc_idx, 2] > 0.05f)
            {
                phi.Add(pc_idx);
                phi.Add(placecell[pc_idx, 2]);
            }
        }
        return phi;
    }

    /* ---------------------
        get feature (sector x ring x agent_vel_dir, encoded, allocentric)       
     --------------------- */
    List<float> get_features_allocentric()
    {
        simulate_hippocampus();
        return code_placecells();
    }

    /* --------------------
       get feature (sector x ring x agent_vel_dir, encoded, egocentric)       
    --------------------- */
    List<float> get_features_egocentric()
    {
        // cast_ray() uses Physics.RaycastAll — detects both agents (tag "pedestrian") and walls (tag "wall").
        return cast_ray();
    }

    /*---------------------------------------------------------------
                                 reward system
    ---------------------------------------------------------------*/

    public float reached_goal()
    {
        return reward_goal;
    }

    public bool ConsumeWallCrashResetPending()
    {
        bool pending = wallCrashResetPending;
        wallCrashResetPending = false;
        return pending;
    }


    void do_jump_action(float vx, float vz)
    {
        Vector3 ray_origin = transform.position;

        //check if about to go outside field
        Vector3 next_position = gameObject.GetComponent<Rigidbody>().position + new Vector3(vx, 0, vz);

        current_velocity = new Vector3(vx, 0, vz) / Time.fixedDeltaTime;

        // Rotate agent to face movement direction
        if (vx != 0f || vz != 0f)
        {
            float targetAngle = Mathf.Atan2(vx, vz) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0, targetAngle, 0);
        }

        // Hjärnans vinklar är uträknade i GLOBALA koordinater, så vi måste använda Space.World.
        transform.Translate(vx, 0, vz, Space.World);
        gameObject.GetComponent<Rigidbody>().velocity = Vector3.zero;

        // visualize trail
        if (VizTrail) DrawLine(ray_origin, next_position, thisColor, 50);
    }

     // Adjust in order to get urgent and non-urgent
    float shapped_reward_goal(GameObject goal)
    {
        if (potential_previous != -1.0f)
        {
            float reward_shape = potential_previous - Vector3.Distance(goal.transform.position, transform.position);
            potential_previous = Vector3.Distance(goal.transform.position, transform.position);

            float discount_factor = get_discount_factor();
            return -discount_factor+Mathf.Max(Mathf.Min(reward_shape, 1.0f), -1.0f);
        }
        else
        {
            potential_previous = Vector3.Distance(goal.transform.position, transform.position);
            return 0.0f;
        }
    }

    float shapped_reward_goals()
    {
        // ONLY USE ONE OF THE FOLLOWING METHODS BELOW TO CALCULATE POTENTIAL.

        /* METHOD 1: Potential of the closest goal */
        float current_potential = float.MaxValue;
        foreach (GameObject goal in goalObjects)
        {
            float dist = Vector3.Distance(goal.transform.position, transform.position);
            if (dist < current_potential)
                current_potential = dist;
        }
        /* METHOD 1 END */

        /* METHOD 2: Average of potentials for all goals 
        float current_potential = 0.0f;
        foreach (GameObject goal in goalObjects)
		{
			float dist = Vector3.Distance(goal.transform.position, transform.position);
			current_potential += 0.5f / (dist + epsilon); // Smooth function 1/(x+ε) which gives more reward for moving closer towards the closest goals than punishment for moving further from the farthest goals
		}
        current_potential /= goalObjects.Count; // Normalize by number of goals
        /* METHOD 2 END */

        /* METHOD 3: Smooth parameterized potential for all goals 
        float current_potential = 0.0f;
        alfa = 1f; // Parameter to control the steepness of the potential function. Higher alfa means more reward for being closer to goals and more punishment for being further away.
        foreach (GameObject goal in goalObjects)
        {
            float dist = Vector3.Distance(goal.transform.position, transform.position);
            current_potential += Mathf.Exp(-alfa * dist); // Smooth function exp(-αx) which gives more reward for being closer to goals and more punishment for being further away, with the steepness controlled by the parameter alfa.
        }
        // TODO: Isn't the following line wrong since we want to reward large values of current_potential (which indicate being close to goals) and punish small values of current_potential (which indicate being far from goals)???
        // current_potential = -1/alfa*Mathf.Log(current_potential); // Apply negative log to convert to a potential where lower values are better (closer to goals) and higher values are worse (further from goals).
        /* METHOD 3 END */
		
        if (potential_previous_multi != -1.0f)
		{
			float reward_shape = potential_previous_multi - current_potential;
			potential_previous_multi = current_potential;
			return -0.01f + Mathf.Max(Mathf.Min(reward_shape, 1.0f), -1.0f);
		}
		else
		{
			potential_previous_multi = current_potential;
			return 0.0f;
		}
    }

    /* Get reward for reaching the goal */
    float get_reward_goal()
    {
        // When we reach the goal, we MUST send +1.0 to the brain!
        // Otherwise the brain will never know that it did the right thing.
        if (reward_goal > 0.0f)
        {
            float val = reward_goal;
            reward_goal = 0.0f;
            return val;
        }

        if (!multipleGoals)
            return shapped_reward_goal(goalObject);
        else
            return shapped_reward_goals();
    }

    float get_reward_collision()
    {
        // Return buffered value and clear it after reading
        float val = reward_collision_buffered;
        reward_collision_buffered = 0.0f;
        return val;
    }

    public void set_parent_array(GameObject[] agents)
    {
	_agents = agents;
    }

    public void SetGridDimensions(float m, float n)
    {
        M = m;
        N = n;
    }
    
    public void setResetPose(Vector3 location, Quaternion pose)
    {
        defaultLocation = location;
        defaultPose = pose;
    }

    /*public void setTimeScale(float global_time_scale)
    {
        time_scale = global_time_scale;
    }*/

    /*public void setDummyAgentPrefab(GameObject newPref)
    {
        dummyNavMeshAgent = newPref;
    }*/

    public void setGoal(GameObject goal)
    {
        goalObject = goal;
        if(goalObject.GetComponent<Collider>() != null) {
            goalObject.GetComponent<Collider>().isTrigger = true;
        }
    }

    public void setGoals(List<GameObject> goals)
    {
        goalObjects = new List<GameObject>();
        for (int i = 0; i < goals.Count; i++)
            {
                goalObjects.Add(goals[i]);
                if(goalObjects[i].GetComponent<Collider>() != null) {
                    goalObjects[i].GetComponent<Collider>().isTrigger = true;
                }
            }
    }

    public void setAgentColor(Color _thisColor)
    {
        thisColor = _thisColor;;
    }

    /*---------------------------------------------------------------
                             motor system
    ---------------------------------------------------------------*/

    public void set_udp(float[] motor_command, bool pause)
    {
	if(!pause)
        {

        float max_speed = get_max_speed();
        float stepScale = max_speed * Time.fixedDeltaTime;

        float angle = motor_command[0];
        float speed = motor_command[1];
        float vx = Mathf.Sin(angle) * speed;
        float vz = Mathf.Cos(angle) * speed;
        do_jump_action(vx * stepScale, vz * stepScale);
        }
    }

    
    // If the agent is urgent, it should prioritze getting to the goal, so it should have a larger discount factor. If not, it can afford to be more patient and explore more, so it should have a smaller discount factor.
    float get_discount_factor()
    {
        if(isSlow) {
            return 0.01f;
        }
        else {
            return Constants.DISCOUNT_FACTOR_DECAY;
        }
    }

    float get_max_speed()
    {
        if(isSlow) {
            return Constants.SLOW_SPEED;
        }
        else {
            return Constants.FAST_SPEED;
        }
    }

}
