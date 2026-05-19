using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Threading;
using System;

public partial class QAgent : MonoBehaviour
{
    public Rigidbody rb;
    public bool RandomReset = false;

    private static Material lineMaterial;

    GameObject[] _agents;

    /* reinforcement learning parameters */

    // ego-centric state-space parameters
    int num_disc = Constants.NumDisc, num_sector = Constants.NumSector, num_relvel = Constants.NumRelvel;
    float[] disc_radii, sector_angles;
    float[,] collisioncell; // [cc_x, cc_y, sigma_radial, sigma_tangential, value, direction]

    // draw ellipe for collison-cells
    public bool vizCollisionCells = false;
    public DrawEllipse _ellipsePrefab;
    List<DrawEllipse> ellipseCollisionCell = new List<DrawEllipse>();

    // allo-centric state-space parameters
    public float M = 30.0f, N = 30.0f; // Will be set by PopulateScene via SetGridDimensions()
    public int NUM_PC; // MxN place-cells
    float[,] placecell;
    float PC_SIZE = 1.5f; //size of place-cell
    float pc_sigma = 1.5f; //variance of place-cell Gaussian
    float potential_previous = -1.0f;
    float potential_previous_multi = -1.0f;

    // draw circle for place-cells
    public bool vizPlaceCell = false;
    public DrawCircle _circlePrefab;
    List<DrawCircle> circlePlaceCell = new List<DrawCircle>();

    // action-space parameters
    public bool VizTrail = false;

    // reward parameters
    float reward_collision = 0, reward_goal;
    float reward_collision_buffered = 0; // Buffered to prevent frame-timing issues
    bool wallCrashResetPending = false;
    bool turnOnTriangleIndicator;
    ShowCollision show_collision;
    float epsilon = 0.5f; // MAX: Prevents reward denominator from reaching zero

    // whatever this is for..
    //[SerializeField]
    //GameObject dummyNavMeshAgent;

    Vector3 defaultLocation;
    Quaternion defaultPose;
    GameObject goalObject;
    List<GameObject> goalObjects = new List<GameObject>();

    /* timing setup */

    //float time_scale = 1.0F;

    /* velocity component */
    
    Vector3 current_velocity;
    Vector3 position_previous;

    /* agent simulation details */

    float AGENT_HEIGHT = 0.0f; // to set-up raycast visuals 
    // 36 rays for 360 degrees
    float RAYCAST_INTERVAL = Mathf.Deg2Rad*10.0f;
    public Color thisColor = new Color(0.5F, 0.5F, 0.5F, 0.5F);

    /* Multiple goals */
    public bool multipleGoals = false;
 
    /* Random reset bounds */
    public float randomResetXMin = -15f;
    public float randomResetXMax = 15f;
    public float randomResetZMin = -15f;
    public float randomResetZMax = 15f;

    // Is the agent urgent or not?
    public bool isSlow = false; 

    // Set rate
    void Awake()
    {
        /* visualize egocentric states */

        Transform[] trans = this.gameObject.GetComponentsInChildren<Transform>(true);
        foreach (Transform t in trans)
        {
            if (t.name == "Canvas")
            {
                show_collision = t.GetComponent<ShowCollision>();
            }
        }
        if (show_collision != null)
        {
            show_collision.UntriggerIndicator(Color.red);
            show_collision.UntriggerIndicator(Color.blue);
        }
    }

    // Intializating Unity
    void Start()
    {
        QualitySettings.vSyncCount = 0;

	/* Initialize allocentric parameters */
	NUM_PC = (int)(M * N);

	/* egocentric state set-up */

	disc_radii = new float[num_disc]; 
	sector_angles = new float[num_sector*2]; 
	
	float baseline = 1.5f;

	for (int disc=0; disc<num_disc; disc++)
        // The radii of the discs are set to increase exponentially, with the baseline parameter controlling the rate of increase.
	    disc_radii[disc] = Mathf.Pow(baseline, disc);
	
	float baseline_theta = Mathf.PI/Mathf.Pow(baseline,num_sector-1);
	
	for (int sector=0; sector<num_sector; sector++)
	    sector_angles[sector] = (Mathf.Pow(baseline,sector)-1)*baseline_theta;
	
	for (int sector=0; sector<num_sector; sector++)
	    sector_angles[num_sector+sector] = - (Mathf.Pow(baseline,sector)-1)*baseline_theta;

        collisioncell = new float[num_sector*2*num_disc*num_relvel, 6];

	for (int sector=0; sector<num_sector*2; sector++)
	    for (int disc=0; disc<num_disc; disc++)
	    {		
		float radius_radial = Mathf.Pow(baseline,disc)*(baseline-1.0f/baseline)/2.0f;
		float radius_tangential = Mathf.Pow(baseline,sector%num_sector)*(baseline-1.0f/baseline)/2.0f*baseline_theta;

		int cc_idx = sector*(num_disc) + disc;
		
		collisioncell[cc_idx,0] = disc_radii[disc]*Mathf.Cos(sector_angles[sector]);
		collisioncell[cc_idx,1] = disc_radii[disc]*Mathf.Sin(sector_angles[sector]);
		collisioncell[cc_idx,2] = radius_radial;
		collisioncell[cc_idx,3] = radius_tangential;
		collisioncell[cc_idx,4] = 0.0f;
		collisioncell[cc_idx,4] = -1.0f;
		
		if(vizCollisionCells && _ellipsePrefab != null)
		{
		    ellipseCollisionCell.Add(Instantiate(_ellipsePrefab));
		    
		    ellipseCollisionCell[sector*num_disc+disc].SetupEllipse
			(radius_radial, radius_tangential,
			 new Vector3( disc_radii[disc]*Mathf.Sin(-sector_angles[sector]),
				      UnityEngine.Random.Range(-0.1f, 0.1f),
				      disc_radii[disc]*Mathf.Cos(sector_angles[sector])),
			 new Color(0.0f, 1.0f, 0.0f, 0.1f),
			 this.gameObject);
		}
		else if (vizCollisionCells && _ellipsePrefab == null)
		{
		    // Prevent out-of-bounds errors later if prefab is missing but visualization is requested
		    ellipseCollisionCell.Add(null);
		}
	    }

        /* allcentric place-cell set-up */

        placecell = new float[NUM_PC, 3];

        int pc_idx = 0;
        for (float x = 0.0f; x<M; x++)
        {
            for (float y = 0.0f; y<N; y++)
            {
                if (pc_idx > NUM_PC)
                {
                    Debug.Log("Wrong index while initializing place-cells!!");
                    break;
                }

                placecell[pc_idx, 0] = (x - M/2.0f + 0.25f*(2.0f*(y%2) - 1.0f))*PC_SIZE + 1.0f; 
                placecell[pc_idx, 1] = (y - N/2.0f - 0.5f)*PC_SIZE + 2.0f;
                placecell[pc_idx, 2] = 0.0f;

                if (vizPlaceCell && _circlePrefab != null)
                {
                    float placeCellVisualRadius = 0.3f;
                    circlePlaceCell.Add(Instantiate(_circlePrefab));
                    circlePlaceCell[pc_idx].SetupCircle
			(new Vector3(placecell[pc_idx, 0], 0.0f, placecell[pc_idx, 1]),
			 placeCellVisualRadius,
			 new Color(0.5f, 0.0f, 0.0f, 0.5f),
			 null);
                }
                else if (vizPlaceCell && _circlePrefab == null)
                {
                    circlePlaceCell.Add(null);
                }

                pc_idx++;
            }
        }

        /* rigidbody setup */

        rb = this.gameObject.GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;
    }

    

    // instantaneous translation+rotation
    

    // instantaneous translation+rotation
    /*void do_jump_action_polar(float action_angle, float action_speed)
    {
        Vector3 ray_origin = transform.position;

        transform.rotation = Quaternion.Euler(0.0f, action_angle, 0.0f); //global rotate 	

        Vector3 next_position = gameObject.GetComponent<Rigidbody>().position + gameObject.transform.forward * (action_speed);

        if (at_edge(next_position)) return;

        gameObject.GetComponent<Rigidbody>().position += gameObject.transform.forward * (action_speed);
        gameObject.GetComponent<Rigidbody>().velocity = Vector3.zero;
	
        // visualize trail
        Vector3 ray_vector = next_position;
        if(VizTrail) DrawLine(ray_origin, ray_vector, thisColor, 50);
    }*/

    /*---------------------------------------------------------------
                             sensory system
    ---------------------------------------------------------------*/

   

    void OnTriggerEnter(Collider col)
    {
        if (col.gameObject == goalObject || goalObjects.Contains(col.gameObject))
        {
            if (turnOnTriangleIndicator && show_collision != null)
                show_collision.TriggerIndicator(Color.blue);

            reward_goal = 1.0f;
            this.gameObject.tag = "Untagged";
        }

        if (col.gameObject.tag == "pedestrian" || col.gameObject.tag == "wall")
        {
            if (turnOnTriangleIndicator && show_collision != null)
                show_collision.TriggerIndicator(Color.red);

            // This value will be returned by get_reward_collision() and then cleared, so that the agent receives the collision penalty for the correct frame without risk of timing issues.
            // This is the penalty for colliding with another agent or a wall.
            reward_collision_buffered = -1.0f;  // Buffer the collision reward (matches paper: -1)
            
            if (col.gameObject.tag == "wall")
            {
                wallCrashResetPending = true;
            }
        }
    }

    void OnTriggerExit(Collider col)
    {
        if (col.gameObject == goalObject || goalObjects.Contains(col.gameObject))
        {
        }

        if (col.gameObject.tag == "pedestrian" || col.gameObject.tag == "wall")
        {
            if (turnOnTriangleIndicator && show_collision != null)
                show_collision.UntriggerIndicator(Color.red);

            // Don't clear reward_collision here; let get_reward_collision() handle it
        }
    }

   

    /*---------------------------------------------------------------
                                 update
    ---------------------------------------------------------------*/

    // Update is called once per frame
    void Update()
    {
        //float avgFrameRate = Time.frameCount / Time.time;

        //Application.targetFrameRate = frame_rate;
        //Time.timeScale = time_scale;
    }

    void FixedUpdate()
    {

    }

    public void reset()
    {
        this.gameObject.tag = "pedestrian";

        if (RandomReset)
	{
	    transform.position = new Vector3(UnityEngine.Random.Range(randomResetXMin, randomResetXMax), 0, UnityEngine.Random.Range(randomResetZMin, randomResetZMax));
	    transform.rotation = Quaternion.Euler(0.0f, UnityEngine.Random.Range(0, 360), 0.0f);
	}
        else
	{
	    transform.position = defaultLocation;
	    transform.rotation = defaultPose;
	}

        reward_goal = 0.0f; reward_collision = 0.0f;
        wallCrashResetPending = false;

        if (turnOnTriangleIndicator && show_collision != null)
            show_collision.UntriggerIndicator(Color.blue);

        current_velocity = Vector3.zero;
        position_previous = Vector3.zero;
        potential_previous = -1.0f;
        potential_previous_multi = -1.0f;
    }

    /*---------------------------------------------------------------
                             utility files
    ---------------------------------------------------------------*/

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(transform.position, 1);
    }

    /* utilities: ray angle to sector index */
    int angle_to_sector(float angle)
    {
        for (int sector = 0; sector < sector_angles.Length - 1; sector++)
        {
            if (angle > sector_angles[sector] && angle <= sector_angles[sector + 1])
                return sector;
        }
        return 0;
    }

    /* utilities: ray angle to sector index */
    int distance_to_annulus(float dist)
    {
        for (int annulus = 0; annulus < disc_radii.Length; annulus++)
        {
            if (dist <= disc_radii[annulus])
                return annulus;
        }
        return -1;
    }

    public void turn_triangle_indicator(bool flag)
    {
        turnOnTriangleIndicator = flag;
    }

    void DrawLine(Vector3 start, Vector3 end, Color color, float duration = 10f)
    {
        if (lineMaterial == null)
        {
            // Try distinct shaders based on Unity version/render pipeline compatibility
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended Premultiply");
            if (shader == null) shader = Shader.Find("Particles/Alpha Blended Premultiply");

            if (shader != null)
            {
                lineMaterial = new Material(shader);
                lineMaterial.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        GameObject myLine = new GameObject("TrailLine");
        myLine.transform.position = start;
        LineRenderer lr = myLine.AddComponent<LineRenderer>();

        if (lineMaterial != null)
        {
            lr.material = lineMaterial;
        }

        lr.startColor = color;
        lr.endColor = color;
        lr.startWidth = 0.3f;
        lr.endWidth = 0.3f;
        lr.SetPosition(0, start);
        lr.SetPosition(1, end);

        GameObject.Destroy(myLine, duration);
    }

}

