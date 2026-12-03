<img width="100%" alt="Road of the Old King" src="Docs/Branding/Title.png" />

# <p align="center">[DOWNLOAD](https://github.com/Ronno7/RoadOfTheOldKing/releases)</p>

<img width="100%" alt="The journey begins: chimney smoke rises over Ardan's Edge as the blue-cloaked traveler approaches a stone bridge over the flowing river." src="Docs/Branding/Banner-Top.gif" />


<p align="center">Top-down 2D action RPG built in Unity 6.3.</p> 

<p align="center"><a href="https://roadoftheoldking.com/showcase">Showcase</a> · <a href="Docs/SystemsOverview.md">Systems overview</a> · <a href="Docs/PlayerAnimation.md">Player animation</a> · <a href="Docs/World.md">World and tilemaps</a> · <a href="CHANGELOG.md">Changelog</a></p>

<img width="100%" alt="Barrow Woods concept art: a flickering bonfire offers refuge among twisted roots and ancient burial stones." src="Docs/Branding/Banner-Middle.gif" />

<p align="center">The current source includes the Tutorial and Green Lowlands opening slice, with exploration, combat, a boss, a Recall puzzle and the first weapon upgrade. Later regions remain in development.</p>

<img width="100%" alt="Storm Highlands concept art: occasional lightning illuminates the old causeway and ruined fortress." src="Docs/Branding/Banner-Bottom.gif" />

<img width="100%" alt="Crown Wastes concept art: the blue-cloaked traveler rests on old paving beside a huge fallen bronze bell and its reflection." src="Docs/Branding/Banner-Crown-Wastes.gif" />

<p align="center">
  <img width="100%" alt="Game loop: explore, fight or solve, progress, and repeat. Axe: throw, reposition, recall. Planned progression: Tutorial, three trials, dungeon, boss." src="Docs/Diagrams/GameLoop.svg" />
</p>

Source available under [PolyForm Strict 1.0.0](LICENSE.md): you're welcome to read and study it for personal or educational use, but not to redistribute it, change it or build on it.

<details>
<summary><b>Credits and references</b></summary>

<br>

Built by Ronno7. Art and animation made with [PixelLab](https://www.pixellab.ai/); fonts, sound effects and code are original to this project.

**Tools**
- [Unity 6.3](https://unity.com/) with the Universal Render Pipeline (2D)
- [PixelLab](https://www.pixellab.ai/): characters, animation, tiles and UI art
- [fontTools](https://github.com/fonttools/fonttools): compiles the hand-drawn pixel fonts
- [MCP for Unity](https://github.com/CoplayDev/unity-mcp): editor automation during development
- [Python](https://www.python.org/) with [Pillow](https://python-pillow.org/): art exporters and palette checks, the pacing simulator and the generated sound effects
- [Cloudflare Workers](https://workers.cloudflare.com/): host the game's website and the developer showcase, redeployed from this repository
- [Inkscape](https://inkscape.org/): the developer world atlas

**Core inspiration**
- *Dark Souls* (FromSoftware): bonfires, place names, deliberate combat ([Miyazaki on strategic challenge and bonfire relief](https://blog.playstation.com/2011/02/04/dark-souls-qa-variety-is-the-spice-of-death/))
- *The Legend of Zelda: A Link to the Past* and *A Link Between Worlds* (Nintendo): top-down exploration and dungeon progression
- God of War's Leviathan Axe and the myth of Thor's Mjölnir: throw-and-recall weapon design ([Vince Napoli, Recalling the Leviathan Axe](https://www.gamedeveloper.com/design/recalling-the-leviathan-axe))
- [*Moonshire*](https://store.steampowered.com/app/2542170/MOONSHIRE/) by Challacade: art direction reference ([Enhancing my game's pixel art!](https://www.youtube.com/watch?v=jBYRUxGmEv0))
- *Pokémon Ruby* (Game Freak): simple, readable sprites

**Techniques and tutorials**
- [SLYNYRD Pixelblog](https://www.slynyrd.com/pixelblog-catalogue): top-down tiles, trees, objects, interiors, palettes, walk cycles and attack animation
- [Pixel Frog, Tiny Swords tilemap guide](https://pixelfrog-assets.itch.io/tiny-swords/devlog/1138989/tilemap-guide): elevation, cliff and stair tile relationships
- Radical Fish Games, CrossCode height-map tooling ([1](https://www.radicalfishgames.com/?p=2475), [2](https://www.radicalfishgames.com/?p=3598)): height planning separate from tile art
- [Derek Yu, pixel art tutorial](https://www.derekyu.com/makegames/pixelart.html)
- [Pedro Medeiros, top-down houses](https://www.patreon.com/saint11/posts/top-down-houses-17397188)
- [Time Fantasy colour style guide](https://finalbossblues.com/timefantasy/style-guide/colors/)
- Unity's guides to [architecting game code with ScriptableObjects](https://unity.com/how-to/architect-game-code-scriptable-objects) and [the state programming pattern](https://learn.unity.com/course/design-patterns/tutorial/develop-a-modular-flexible-codebase-with-the-state-programming-pattern): tuning in data and the axe's state machine
- [NVIDIA GPU Gems, waving grass](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-7-rendering-countless-blades-waving-grass): interactive grass
- [Lisa Brown, Hyper Light Drifter level design (GDC 2017)](https://media.gdcvault.com/gdc2017/Presentations/Brown_Lisa_Applying_3D_Level.pdf)
- [Jolie Menzel, puzzle level design workshop (GDC 2016)](https://media.gdcvault.com/gdc2016/Presentations/Menzel_Jolie_Level%20Design%20Workshop.pdf) and [Lime Forsberg, Water Temple breakdown](https://www.limeforsberg.com/water-temple)
- [Zhou and Forbes, Data Feel](https://arxiv.org/abs/2210.03800) and [Folmer Kelly, Don't Juice It or Lose It (GDC)](https://www.gdcvault.com/play/1021398/Don-t-Juice-It-or): feedback design
- [Stardew Valley's character creator](https://stardewguide.com/?p=3949): hue, saturation and brightness bars for the cloak colour
- Bugnet on [settings menus](https://bugnet.io/blog/how-to-design-a-settings-menu-players-can-navigate) and [controller navigation](https://bugnet.io/blog/how-to-design-menu-navigation-that-works-on-controller)
- [Xbox Accessibility Guideline 102](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/102): readable interactive elements
- Pacing research: [Michael Booth, The AI Systems of Left 4 Dead](https://www.readkong.com/page/the-ai-systems-of-left-4-dead-michael-booth-valve-9664541), [Mark Davies, Examining Game Pace](https://www.gamedeveloper.com/design/examining-game-pace-how-single-player-levels-tick), [Trinity: intensity ramps](https://www.gamedeveloper.com/design/trinity-part-6-intensity-ramps), [Koichi Hayashida on Mario level design](https://www.gamedeveloper.com/design/the-secret-to-i-mario-i-level-design), [The Level Design Book: Undead Burg](https://book.leveldesignbook.com/studies/sp/undead-burg), [PaceMaker (2024)](https://arxiv.org/abs/2408.15001)
- Combat design research: [Anatomy of an Enemy Attack in Dark Souls 3](https://www.gamedeveloper.com/game-platforms/anatomy-of-an-enemy-attack-in-dark-souls-3), [Bart Vossen on melee enemy AI](https://www.gamedeveloper.com/design/enemy-design-and-enemy-ai-for-melee-combat-systems), [GDKeys, Anatomy of an Attack](https://gdkeys.com/keys-to-combat-design-1-anatomy-of-an-attack/), [The AI of DOOM (2016)](https://www.gamedeveloper.com/design/cyber-demons-the-ai-of-doom-2016-), [The Level Design Book](https://book.leveldesignbook.com/process/combat/enemy), [Mark Foster on Titan Souls](https://www.gamedeveloper.com/design/game-design-deep-dive-one-hit-kills-in-i-titan-souls-i-)

</details>
