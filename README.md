# LOOPS

**The world resets. ECHO remembers.**

[🎮 Play the game](https://rkodeny.itch.io/loops)

## Overview

LOOPS is a cooperative sci-fi puzzle game built in Unity and C#. Players work alongside ECHO, an autonomous robot that learns through reinforcement learning, to escape a space station trapped in a time loop.

## Purpose

The project explores how reinforcement learning can be integrated into interactive games, where an agent's learned behaviour directly influences the player's ability to progress.

## Knowledge Applied

- Reinforcement learning using tabular Q-learning
- State-space and action-space design
- Reward engineering and epsilon-greedy exploration
- Persistent learning across episodes
- Discrete environment simulation and game-state management
- Policy evaluation, benchmarking and performance analysis

## Implementation

The robot observes its grid position and the status of power circuits, then selects from four possible movement actions. It updates its Q-values based on rewards and penalties instead of following a predefined path.

The player activates circuits while the robot learns to reach the terminal. Both objectives must be completed to escape. When time expires, the environment resets, but the robot retains its learned policy.

## Features

- Four progressively challenging missions
- Autonomous learning companion
- Persistent robot memory
- Accelerated training and random-policy benchmarking
- CSV export for experimental analysis
- Browser-playable WebGL build

## Results

In the initial Unity prototype, the robot achieved:

| Metric | Result |
|---|---:|
| Training episodes | 40 |
| Overall success rate | 85% |
| Final 10 episode success rate | 100% |
| Shortest route achieved | 8 steps |

The complete game's four environments also passed independent map-reachability and Q-learning simulation tests.

## Technologies

Unity 6.7 LTS · C# · Q-learning · Python (validation) · WebGL

## Run Locally

1. Clone this repository and open it in Unity Hub.
2. Open `Assets/Loops/Loops.unity`.
3. Press Play and begin the expedition.

## Development

Developed as a first applied reinforcement learning and game development project.