import matplotlib as mpl
import matplotlib.pyplot as plt
import numpy as np
import math
import argparse

plt.close('all')

# parse world propeties
tag = ["goal", "collide"]
parser = argparse.ArgumentParser(description='Plot reward for n agents.')
parser.add_argument("-n", "--num_agents", type=int, default=1, help='number of agents')
args = parser.parse_args()
NUM_AGENTS = args.num_agents

# plot properties
REWARD_SIGN = {"goal": 1, "collide": -1}
PATH = "../data/trial."

BIN_SIZE = 100
LAST_N_UPDATES = 500

# ÄNDRING 1: Rätt antal rader och kolumner (1 rad, 2 kolumner). Döp axlarna till 'axes' för tydlighet.
fig, axes = plt.subplots(nrows=1, ncols=len(tag), figsize=(15, 7.5), dpi=80, facecolor='w', edgecolor='k')

for i, goal_tag in enumerate(tag):
    
    reward_vec = []
    for idx in range(0, NUM_AGENTS):            
        reward = np.fromfile(PATH+goal_tag+"."+str(idx)+".log", np.float32)[:] * REWARD_SIGN[goal_tag]
        if reward.shape[0] > LAST_N_UPDATES:
            reward = reward[-LAST_N_UPDATES:]
        reward_vec.append(reward)

    T = np.array(range(0, reward.shape[0]))
    
    # ÄNDRING 2: Välj rätt axel direkt från den array vi skapade i början
    ax = axes[i]

    reward_avg = np.mean(np.asarray(reward_vec), 0)
    reward_std = np.std(np.asarray(reward_vec), 0)

    ax.plot(T, reward_avg, 'g', linewidth=2.5, alpha=0.5)        
    ax.fill_between(T, reward_avg+reward_std, reward_avg-reward_std, linewidth=0.0, facecolor='gray', alpha=0.5)
    
    ax.set_xlabel(r'iteration', fontsize=20)
    ax.set_ylabel(r'$<$' + goal_tag + r'$>$', fontsize=20)
    
    ax.tick_params(labelsize=15)

    if goal_tag == "goal":
        ax.set_ylim(0, 40)
        ax.legend(['mean', 'std'], loc='upper left')
    else:
        ax.set_ylim(-1, 25)
        ax.legend(['mean', 'std'], loc='upper right')
            
print("Number of updates shown: ", reward.shape[0])        
fig.tight_layout()
plt.savefig("see-reward.png", bbox_inches='tight')
plt.show()