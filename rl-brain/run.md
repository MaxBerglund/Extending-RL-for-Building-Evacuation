Use this directory to run the rl-brain.

Before running the rl-brain, make sure to create a directory named "data" in the rl-brain directory. This is where the output of the rl-brain will be stored.

```bash
mkdir data
```

If you are running using WSL, make sure to mirror the network to the WSL environment.

To compile the rl-brain, use the following command:

```bash
make all
```

To clear the outputs, use the following command:

```bash
make clean
```

Make sure the number of agents is equal to the number of agents in PopulateScene.
The rl-brain now supports separate counts for slow and fast agents.
To run the rl-brain, use the following command:

```bash
mpirun -np <number_of_agents> ./EmptyBrain train <num_slow_agents> <num_fast_agents>
```

Example:

```bash
mpirun -np 20 ./EmptyBrain train 8 12
```

`-np` must match `num_slow_agents + num_fast_agents`.

Output of the rl-brain will be stored in this directory "/data"

## NyaMatsalen

Scenariot väljs i Unity via `PopulateScene.Scenario`. I koden finns `NyaMatsalen` och `NyaMatsalenMulti`, så välj någon av dem innan du kör träningen.

## Plotta reward

För att köra `see_reward.py`, gå till `plotter/` först så att skriptet hittar loggarna i `../data`.

```bash
cd plotter
python see_reward.py --num_agents <antal_agenter>
```

Exempel:

```bash
cd plotter
python see_reward.py --num_agents 20
```

Skriptet läser `trial.goal.*.log` och `trial.collide.*.log` från `data/` och sparar en bild som `see-reward.png`.