# Extending-RL-for-Building-Evacuation
This repository contains a cleaned up version of the code used by Max Berglund and Arvid Nordström in their KTH Bachelor's Thesis "Extending Reinforcement Learning for Building Evacuation Simulation by Integrating Urgency & Multi-Exits".

This work extends the work of Ravichandran et al. "Pedestrian simulation as multi-objective reinforcement learning" (2018) which modelled RL agents in Unity as pedestrians who were tasked with two simultaneous goals: 1. reaching pre-determined goals and 2. avoiding collisions. These were implemented as separate modules which are later combined in an action-selection decision process, which was shown to be effective in generating plausible pedestrian behaviour in comparison with other state-of-the-art methods from that period.

The code is an extended version of the code found in the following repositories linked in the work of Ravichandran et al.:
- https://github.com/nbrav/clever-walkers
- https://github.com/keanudicap/CrowdSimulateStateOfArt

## Directory Contents
- **Unity-Project**: Ready to execute Unity project folder with RL-scripts.
- **rl-brain**: RL backend for storing and plotting agent data.
- **CrowdSimulateStateOfArt**: Ready to executre Unity project with tools to run other models (Zombie & Menge), for comparison to the RL model.

## How-to-run
Running Unity: 'unity_project/' directory includes scripts need for Unity.

1. When inside Unity, run a Object with PopulateScene.cs script. It will generate (multiple) agents, running on QAgent.cs and ZombieAgent.cs scripts, and create a UDP server to listen for the brain.

Running the brain on Personal Computer: rl-brain directory includes scripts to run the brain network.

1. Compile the EmptyBrain.cpp file like:

> mpic++ -std=c++11 -o EmptyBrain EmptyBrain.cpp

or

> make

2. Execute (after playing Unity) with 8 being <num_agents> same as number of agents in Unity, with 8 calm agents and 0 urgent agents.

> mpirun -np 8 ./EmptyBrain 8 0

3. When you want to clear the memory of the agents, run the following command which clears the /data directory

> make clean

## Requirements
1. Unity (works on version 2017.2.0f3 Personal)
2. Python (for plotting; works on version 2.7.6)
