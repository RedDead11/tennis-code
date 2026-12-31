# Tennis: C# source code

[![Tennis match in a floodlit stadium](docs/tennis.jpg)](https://daudhassan.vercel.app/tennis.html)

**[Play it in your browser](https://daudhassan.vercel.app/tennis.html)** (keyboard or controller)

An arcade-style tennis game made in Unity 6. Charge it, aim it, smash it, against the AI or a friend online.

This repository has the game's C# scripts and shaders, for reading. The 3D models, sounds and third-party plugins aren't included, so it won't open as a full Unity project.

## Good places to start

| File | What it does |
| --- | --- |
| [`BallFlight.cs`](Assets/Scripts/Ball/BallFlight.cs) | How each spin changes the ball in flight and off the bounce, in one place so the ball and the landing marker always agree |
| [`NetBall.cs`](Assets/Scripts/Networking/NetBall.cs) | Smooth online ball: the host sends each hit and bounce, and the guest flies the ball itself, fast-forwarded by the network delay |
| [`AIOpponent.cs`](Assets/Scripts/AI/AIOpponent.cs) | Reads the ball, runs to a good contact point and picks a shot to suit the situation, at three difficulties |
| [`NetMatch.cs`](Assets/Scripts/Networking/NetMatch.cs) | Runs an online match: the host applies the rules and shares the score, serve and match events |
| [`ScoreManager.cs`](Assets/Scripts/Point%20System/ScoreManager.cs) | Tennis scoring |
| [`TennisCrowd.shader`](Assets/Resources/Shaders/TennisCrowd.shader) | The animated stadium crowd |

## Features

**On court**

- Full tennis rules: serve from the correct court, faults and double faults, lets, aces,
  deuce and advantage, tiebreak at 6–6, best of 1 / 3 / 5 sets
- Serve power meter — hold to charge: the green zone is a perfect serve, the red end is an overhit
- Flat and **kick** serves; pick your spot on the baseline before you serve
- Four shots — **flat, slice, topspin, lob** — each with its own flight and bounce
- **Smash** any high ball from inside the court
- Aim with the stick or move keys; a landing marker shows where the ball is going
- AI opponent with three difficulties that serves, rushes the net, lobs and smashes

**Online**

- Play a friend online: one player hosts and gets a short join code, the other types it in
- No port forwarding — connections go through Unity Relay
- Works in the browser (WebGL) and on Windows, and the two can play each other

**Look and feel**

- Floodlit stadium with an animated crowd that reacts to the match
- Scrolling LED boards (live serve speed, flashes for aces and games) and a live score screen
- Umpire's chair, ball kids who follow the ball, custom court / ball / player shaders
- Crowd that hushes for the serve, ovations for long rallies, net-cord and wall sounds
- Hit-stop, camera shake, shot pop-ups and a full HUD

## Controls

| Action | Keyboard | Controller |
| --- | --- | --- |
| Move / aim | W A S D or arrow keys | Left stick |
| Flat shot / serve | Space | A |
| Slice | J | X |
| Topspin / kick serve | K | Y |
| Lob | L | B |
| Serve | T | RB |
| Next point | R | LB |
| Pause | Esc | Menu |

All bindings can be changed in **Controls** (main menu or pause menu).

**Tips:** hold a shot button to charge power and release as the ball arrives. Before your serve,
left / right walks you along the baseline; once the toss starts, the stick aims.

## Playing online

1. Main menu → **Multiplayer** → **Host**. The court opens with your join code.
2. Your friend: **Multiplayer** → **Join**, types the code, and walks onto the other end.

If your rival leaves, the host keeps the same code and waits for a new one.

## Tech

- Netcode for GameObjects + Unity Multiplayer Services (sessions with Relay over secure WebSockets)
- Input System with rebindable keyboard and controller bindings
- UI Toolkit menus, HUD and pause screens; DOTween for UI motion
- Custom URP shaders for the court, ball, player rim light and crowd

## Project layout

```
Assets/Scripts/
  AI/            AI opponent
  Ball/          ball physics, spin flight, rules, landing prediction
  Player/        movement, serve, shots
  Point System/  scoring, serve rules, match stats
  Networking/    online sessions, match sync, ball sync
  Feel/          match events, effects, aim marker
  Art/           crowd, court dressing, LED boards, shader drivers
  UI/            menu, HUD, pause, settings, rebinding
Assets/Resources/Shaders/  court, ball, crowd and player rim light
```

## License

Copyright © 2026 Daud Hassan. All rights reserved. You're welcome to read the code; please ask before reusing it.

More of my work: **[daudhassan.vercel.app](https://daudhassan.vercel.app)**
