#define _VERBOSE_UDP false
#define _VERBOSE_AS false

#define LEARNING true

#include "../constants.h"
#define PORT BRAIN_PORT
#define CLOCK_PRECISION 1E9

#define UNITY_IP "0.0.0.0"  // enter your PC IP here
#define THIS_IP "127.0.0.1" // use if running Brain & Unity in same system

#include <iostream>
#include <iomanip>
#include <cstdlib>
#include <cstdio>
#include <string.h>
#include <netdb.h>
#include <sys/socket.h>
#include <arpa/inet.h>
#include <vector>
#include <fstream>
#include <time.h>
#include <cerrno>
#include <mpi.h>
#include <random>
#include <chrono>

using namespace std;

#include "RLBrain.cpp"
#include "action_selection.cpp"

// NUM_PC defined in constants.h

int main(int argc, char **argv)
{  
	/* setting-up MPI */
	
        int _size, _rank, _master;

	MPI_Init(NULL, NULL);
	MPI_Comm_size(MPI_COMM_WORLD, &_size);
	MPI_Comm_rank(MPI_COMM_WORLD, &_rank);

	char processor_name[MPI_MAX_PROCESSOR_NAME]; int name_len;
	MPI_Get_processor_name(processor_name, &name_len);
	_master = (_rank==0);
	srand((unsigned)time(NULL)+_rank);

	/* parsing parameter */
	int arg_offset = 1;
	bool TRAIN = false;

	if (argc > 1)
	{
	  if (strcmp(argv[1], "train") == 0)
	  {
	    TRAIN = true;
	    arg_offset = 2;
	  }
	  else if (strcmp(argv[1], "test") == 0)
	  {
	    TRAIN = false;
	    arg_offset = 2;
	  }
	}

	int numSlowAgents = 0;
	int numFastAgents = _size;

	if (argc >= arg_offset + 2)
	{
	  char* end_ptr = nullptr;

	  errno = 0;
	  long parsedSlow = strtol(argv[arg_offset], &end_ptr, 10);
	  bool slowOk = (errno == 0 && end_ptr != argv[arg_offset] && *end_ptr == '\0' && parsedSlow >= 0);

	  errno = 0;
	  long parsedFast = strtol(argv[arg_offset + 1], &end_ptr, 10);
	  bool fastOk = (errno == 0 && end_ptr != argv[arg_offset + 1] && *end_ptr == '\0' && parsedFast >= 0);

	  if (!slowOk || !fastOk)
	  {
	    if (_master)
	      std::cerr << "Usage: ./EmptyBrain [train|test] <num_slow_agents> <num_fast_agents>" << std::endl;
	    MPI_Finalize();
	    return 1;
	  }

	  numSlowAgents = static_cast<int>(parsedSlow);
	  numFastAgents = static_cast<int>(parsedFast);
	}

	int NUM_AGENTS = numSlowAgents + numFastAgents;
	if(_size != NUM_AGENTS)
	{
	  if (_master)
	    std::cerr << "Mismatch between MPI ranks (" << _size << ") and agent counts slow+fast (" << NUM_AGENTS << ")." << std::endl;
	  MPI_Finalize();
	  return 1;
	}

	bool isSlow = (((_rank + 1) * numSlowAgents / _size) != (_rank * numSlowAgents / _size));

	if(_master)
	  if(TRAIN)
	    std::cout<<"Training.."<<std::endl;
	  else
	    std::cout<<"Testing.."<<std::endl;

	if(_master)
	  std::cout << "Agents: slow=" << numSlowAgents << ", fast=" << numFastAgents << ", total=" << NUM_AGENTS << std::endl;
	
	/* create variables for master thread */

	// allo-centric state (sparse-coding)
	int* phi_goal_idx; float* phi_goal_val; int num_phi_goal=0;
	int* phi_goal_idx_prev; float* phi_goal_val_prev; int num_phi_goal_prev=0;
	
	phi_goal_idx = new int[225]; phi_goal_val = new float[225];
	phi_goal_idx_prev = new int[225]; phi_goal_val_prev = new float[225];

	// ego-centric state (sparse-coding)
	int* phi_collide_idx; float* phi_collide_val; int num_phi_collide=0;
	int* phi_collide_idx_prev; float* phi_collide_val_prev; int num_phi_collide_prev=0;

	phi_collide_idx = new int[1000]; phi_collide_val = new float[1000];
	phi_collide_idx_prev = new int[1000]; phi_collide_val_prev = new float[1000];

	// action coding
	int direction_size=DIRECTION_SIZE, speed_size=SPEED_SIZE;

	float *action = new float[direction_size*speed_size],
	  *action_previous = new float[direction_size*speed_size],
	  *action_collide = new float[direction_size*speed_size];	

	float action_angle = 0.0,
	  action_previous_angle = 0.0f,
	  action_collide_angle = 0.0;
	
	for(int action_idx=0; action_idx<direction_size*speed_size; action_idx++)
	{
	  action[action_idx]=0.0;
	  action_previous[action_idx]=0.0;
	}
	
	double *policy_goal, *policy_collide; double* policy_behaviour = new double[direction_size*speed_size];

	// rewards
	float reward_goal=0.0, reward_collide=0.0;

	// message coding
	float sensor_msg[1000];
	float motor_msg[2];  // (v_x,v_y)
	float heading_direction = 0.0;
	float terminal_goal_event = 0.0f;
	
	/* create (multi-)brain objects */
	
	qbrain brain_goal(_rank,"goal",NUM_PC,direction_size*speed_size,direction_size,speed_size, isSlow); // allocentric
	qbrain brain_collide(_rank,"collide",EGO_STATE_SIZE,direction_size*speed_size,direction_size,speed_size, isSlow); // egocentric (max idx = (num_relvel-1)*num_cc + num_cc-1 = 7*120+119 = 959)

	/* trial variables */
	
	std::srand (time(NULL)+_rank);
	int timestep=0;
	int test_trial_counter = 0; // Counts the number of trials completed during testing
	int trial_total_steps = 0; // Flow rate: counts steps for all agents in a trial, resets when global reset signal is received from simulator
	int agent_active_steps = 0; // Counts steps for an agent in a trial, resets when global reset signal is received from simulator or when individual reset signal is received for the agent
	bool reached_goal_this_trial = false; // Time to exit & Successful exit percentage: Tracks whether the agent has reached the goal in the current trial
	int time_to_exit = -1; // Time to exit: Records the number of steps taken by the agent to reach the goal in the current trial. Set to -1 if the agent has not reached the goal
	int num_collisions = 0; // Number of collisions: Counts the number of collisions the agent has experienced in the current trial
	float reward_goal_trial=0, reward_collide_trial=0;
	float temp, temp_max=1.0, temp_min=0.15;
	int HALTING=false;
	bool STOP_TESTING=false;
	bool STOP_TRAINING=false;
	int train_log_writes = 0;

	unsigned seed;

	/* setting-up socket material*/

	struct sockaddr_in remaddr;	/* remote address */
	socklen_t addrlen = sizeof(remaddr);		/* length of addresses */
	int recvlen=-1;			/* # bytes received */	
	int fd;				/* our socket */ /* music-osc: udpSocket */       
	int msgcnt = 0;			/* count # of messages we received */
	
        /* creating socket for each rank */

	if ((fd = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP)) == -1) 
	{ 
	  perror("cannot create socket\n");
	  return 0;
	}
	memset((char *)&remaddr, 0, sizeof(remaddr));
	remaddr.sin_family = AF_INET;
	remaddr.sin_port = htons(PORT+_rank); 	
	if (inet_aton(THIS_IP, &remaddr.sin_addr)==0) 
	{
	  fprintf(stderr, "inet_aton() failed\n");
	  exit(1);
	}
	
	// gearing up brains
	
	brain_goal.reset(); brain_collide.reset();

	if(_master) printf("\nGearing up \"%s\" system for %d rl-brain..\n", processor_name, _size);

	// learning and trial meta-paremeters
	
	float Tr = 200*1000, Te = 10*1000;

	motor_msg[0] = 0.0f; motor_msg[1] = 0.0f; // DEBUGINN
	
	// >---------------------------------------------------> //
	// ^                    master loop                    v //
	// <---------------------------------------------------< //
	for (;;)
	{
	  trial_total_steps++;

	  // set temperature
	  if(timestep<Tr && TRAIN)
	    temp = timestep/Tr*(temp_min-temp_max) + temp_max;
	  else
	    temp = temp_min;
	  
	  // ---------------------send action-----------------------------
	  if (sendto(fd, &motor_msg[0], sizeof(float)*2, 0, (struct sockaddr *)&remaddr, addrlen) < 0) perror("sendto");
	    
	  // -----------------------receive observations------------------
	  for(;;)
	  {
	    recvlen = recvfrom(fd, sensor_msg, sizeof(float)*1000, 0, (struct sockaddr *)&remaddr, &addrlen);
	    if (recvlen<0) {printf("Uh oh! Something horrible happened with the simulator\n");break;}
  	    
	    // if global reset for all agents
	    if(recvlen==2*sizeof(float) && sensor_msg[0]==std::numeric_limits<float>::max()) 
	    {
          if (!TRAIN) {
            test_trial_counter++;
			if(test_trial_counter > MAX_ITER_EVAL) // End testing after a certain number of steps
				{
					if (_master)
					std::cout << "Reached maximum evaluation steps (" << MAX_ITER_EVAL << "). Ending testing." << std::endl;
					STOP_TESTING = true;
					break;
				}
			int local_success = reached_goal_this_trial ? 1 : 0;
            int local_time_to_exit = reached_goal_this_trial ? time_to_exit : 0;
            int local_num_collisions = num_collisions;
            
            int global_success = 0;
            int global_time_to_exit = 0;
            int global_num_collisions = 0;
            int global_trial_total_steps = 0;

            MPI_Reduce(&local_success, &global_success, 1, MPI_INT, MPI_SUM, 0, MPI_COMM_WORLD);
            MPI_Reduce(&local_time_to_exit, &global_time_to_exit, 1, MPI_INT, MPI_SUM, 0, MPI_COMM_WORLD);
            MPI_Reduce(&local_num_collisions, &global_num_collisions, 1, MPI_INT, MPI_SUM, 0, MPI_COMM_WORLD);
            MPI_Reduce(&trial_total_steps, &global_trial_total_steps, 1, MPI_INT, MPI_MAX, 0, MPI_COMM_WORLD);

            if (_master) {
                float successful_exit_percentage = (float)global_success / NUM_AGENTS * 100.0f;
                float mean_time_to_exit = global_success > 0 ? ((float)global_time_to_exit / global_success) * TIME_STEP : 0.0f; // Unity runs the loop at TIME_STEP simulation seconds per step 
                float simulation_time_units = global_trial_total_steps * TIME_STEP;
                float flow_rate = simulation_time_units > 0 ? (float)global_success / simulation_time_units : 0.0f;
                float mean_collisions = (float)global_num_collisions / NUM_AGENTS;

                std::cout << "\n--- TESTING METRICS ---" << std::endl;
				std::cout << "Trial nr.: " << test_trial_counter << std::endl;
                std::cout << "Mean time to exit: " << mean_time_to_exit << std::endl;
                std::cout << "Successful exit percentage: " << successful_exit_percentage << " %" << std::endl;
                std::cout << "Flow rate: " << flow_rate << std::endl;
                std::cout << "Mean number of collisions: " << mean_collisions << std::endl;
                std::cout << "-----------------------" << std::endl;
            }
          }

          trial_total_steps = 0;
          agent_active_steps = 0;
          reached_goal_this_trial = false;
          time_to_exit = -1;
          num_collisions = 0;

	      for(int action_idx=0; action_idx<direction_size*speed_size; action_idx++)
		action_previous[action_idx] = -1;

	      brain_goal.reset(); brain_collide.reset();
	      
	      brain_goal.trial_log(float(reward_goal_trial));
	      brain_collide.trial_log(float(reward_collide_trial));

	      if (TRAIN)
	      {
	        train_log_writes++;
	        if (train_log_writes >= MAX_TRAIN_LOG_WRITES)
	        {
	          if (_master)
	            std::cout << "Reached maximum training log writes (" << MAX_TRAIN_LOG_WRITES << "). Ending training." << std::endl;
	          STOP_TRAINING = true;
	          break;
	        }
	      }
	      
	      reward_goal_trial=0;
	      reward_collide_trial=0;

	      HALTING=false;
	    }	    
	    else if(recvlen==sizeof(float) && sensor_msg[0]==std::numeric_limits<float>::max()) // if reset agent (individual)
	      HALTING=true;
	    else
	      break;
	  }

	  if (STOP_TESTING || STOP_TRAINING)
	    break;

	  if(HALTING)
	  {
	    if(_VERBOSE_UDP && _master)
	      printf("\n\n\nRESET! [AgIdx:%d T:%d] ",_rank,timestep); fflush(stdout);
	    continue;
	  }

	  // debug printing
	  if(_VERBOSE_UDP && _master) 
	  {
	    printf("\n\n\nRAW_UDP [AgIdx:%d T:%d] ",_rank,timestep);
	    
	    printf("[Out:%f,%f] ->",motor_msg[0],motor_msg[1]);
	    printf(" [In:");
	    for(int idx=0;idx<recvlen/sizeof(float);idx++)
	      printf("%0.1f,",sensor_msg[idx]); printf(" ]");	    
	    fflush(stdout);
	  }

	  // -------------------------------------------------------------
	  // ----------------extract from observations--------------------
	  // {K+5, #phi_goal, phi_goal_idx0, phi_goal_val0, phi_goal_idx1, phi_goal_val1,.., phi_collide_0,..,phi_collide_{K-1},reward_goal,reward_collide,terminal_goal_event,heading_dir}
	  int sensor_msg_idx = 1;

	  if(_VERBOSE_UDP && _master) cout<<"\n";
	  
	  // Extract allocentric state
	  num_phi_goal = int(sensor_msg[sensor_msg_idx++]);	  
	  if(_VERBOSE_UDP && _master) cout<<"\nRANK:"<<_rank<<"\n#S="<<num_phi_goal<<" (";
	  for(int phi_idx=0; phi_idx<num_phi_goal; phi_idx++)
	  {
	    phi_goal_idx[phi_idx] = int(sensor_msg[sensor_msg_idx++]);
	    phi_goal_val[phi_idx] = sensor_msg[sensor_msg_idx++];
	    if(_VERBOSE_UDP && _master) cout<<phi_goal_idx[phi_idx]<<"->"<<phi_goal_val[phi_idx]<<",";
	  }
	  if(_VERBOSE_UDP && _master) cout<<")";
	  	  
	  //Extract egocentric state vector
	  num_phi_collide = sensor_msg[sensor_msg_idx++]; 
	  if(_VERBOSE_UDP && _master) cout<<"\n#X="<<num_phi_collide<<" (";
	  for(int phi_idx=0; phi_idx<num_phi_collide; phi_idx++)
	  {
	    phi_collide_idx[phi_idx] = int(sensor_msg[sensor_msg_idx++]);
	    phi_collide_val[phi_idx] = sensor_msg[sensor_msg_idx++];
	    if(_VERBOSE_UDP && _master) cout<<phi_collide_idx[phi_idx]<<"->"<<phi_collide_val[phi_idx]<<",";
	  }
	  if(_VERBOSE_UDP && _master) cout<<")";

	  // extract rewards and heading direction
	  reward_goal = float(sensor_msg[int(sensor_msg_idx++)]);
	  reward_collide = float(sensor_msg[int(sensor_msg_idx++)]);
	  terminal_goal_event = float(sensor_msg[int(sensor_msg_idx++)]);
	  reward_goal_trial += reward_goal;
	  reward_collide_trial += reward_collide;
	  
	  if (terminal_goal_event > 0.5f && !reached_goal_this_trial) {
	      reached_goal_this_trial = true;
	      time_to_exit = agent_active_steps;
	  }
	  if (reward_collide < 0.0f) {
	      num_collisions++;
	  }
	  
	  heading_direction = sensor_msg[int(sensor_msg_idx++)];

	  if(_VERBOSE_UDP && _master)
	    cout<<" R1:"<<reward_goal<<" R2:"<<reward_collide<<" HD:"<<heading_direction<<" "<<sensor_msg_idx<<"?="<<sensor_msg[0]+1;

	  // -------------------------------------------------------------
	  // ----------------simulate the "Brain"-------------------------	  
	  msgcnt++;

	  // get policies from all modules
	  brain_goal.set_temp(temp);
	  brain_collide.set_temp(temp);
	  
	  // policy_goal = brain_goal.compute_policy_cont(num_phi_goal,phi_goal_idx,phi_goal_val); // For continuous action space
	  policy_goal = brain_goal.get_policy(num_phi_goal,phi_goal_idx,phi_goal_val);
	  policy_collide = brain_collide.get_policy(num_phi_collide,phi_collide_idx,phi_collide_val);
	  geocentricate(policy_collide, direction_size, speed_size, heading_direction);

	  // combine to behavioural policy
	  action_selection(policy_behaviour, policy_goal, policy_collide, action_previous, direction_size*speed_size, heading_direction, _master*_VERBOSE_AS);

	  // convert to action distribtions: find motor command (direction,speed) from action distributions
	  brain_goal.get_motor_msg(policy_behaviour, action, motor_msg);
	  //brain_goal.get_motor_msg_cont(motor_msg); // Conflicts with previous line
	  egocentricate(action_collide, action,direction_size, speed_size, heading_direction); 

	  /*seed = std::chrono::system_clock::now().time_since_epoch().count();
	  std::normal_distribution<double> N_x(policy_goal[0],policy_goal[1]);
	  std::normal_distribution<double> N_y(policy_goal[2],policy_goal[3]);
	  std::default_random_engine generator(seed);
	  
	  motor_msg[0] = fmax(fmin(N_x(generator),1),-1);
	  motor_msg[1] = fmax(fmin(N_y(generator),1),-1);*/

	  // history action module
	  for(int action_idx=0; action_idx<direction_size*speed_size; action_idx++) {
	    action_previous[action_idx] = action[action_idx];}
	  
	  if(LEARNING)
	  {
	    brain_goal.update_importance_samples(policy_goal, policy_behaviour, action);
	    brain_collide.update_importance_samples(policy_collide, policy_behaviour, action);
		  
	    brain_goal.advance_timestep(num_phi_goal,phi_goal_idx,phi_goal_val,action,reward_goal,timestep);
	    brain_collide.advance_timestep(num_phi_collide,phi_collide_idx,phi_collide_val,action_collide,reward_collide,timestep);
	  }

	  // s = s' 
	  brain_goal.set_state(num_phi_goal,phi_goal_idx,phi_goal_val);
	  brain_collide.set_state(num_phi_collide, phi_collide_idx, phi_collide_val);

	  // a = a'
	  brain_goal.set_action(action, motor_msg[0]);
	  //brain_goal.set_action_cont(motor_msg[0],motor_msg[1]); // Continuous action space
	  brain_collide.set_action(action_collide, motor_msg[0]);

	  delete[] policy_goal;
	  delete[] policy_collide;
	  
	  timestep++;
	  agent_active_steps++;

	  if(_master && msgcnt%1000==1)
	    printf("\n*[t:%d,temp=%f]",timestep,temp);
	}
	MPI_Finalize();
}
