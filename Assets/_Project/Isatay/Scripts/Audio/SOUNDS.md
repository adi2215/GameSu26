# Звуки игры (SFXMint)

Источник — библиотека [SFXMint](https://sfxmint.com), лицензия **CC0-1.0** (без указания авторства).

**Звуки сгенерированы ИИ / синтезированы.** При публикации в Steam или на itch.io это нужно указать в раскрытии
об использовании ИИ: https://sfxmint.com/guides/steam-ai-disclosure-sound-effects

Клипы лежат в `Assets/_Project/Isatay/Resources/IsatayAudio/`. Имя файла — snake_case звука из `SfxCatalog.cs`
(`SwordSwing` → `sword_swing.mp3`); варианты — `_2`, `_3` (играются вперемешку, один и тот же дважды подряд не звучит).
Звук без файла просто молчит. Импорт — `Isatay/Scripts/Editor/IsatayAudioImporter.cs` (эффекты — моно,
фоны `ambience_*` — потоком).

Выбор делался на страницах прослушивания SFXMint: `02c476470b` (40 событий), `d8de0a2bfd` (замены по заметкам).

## Установлено

Большинство файлов — оригиналы MP3 без изменений. 10 файлов обработаны ffmpeg 9.1 (перед кодированием — промежуточный WAV) (перекодирование
`libmp3lame 192k`); их оригиналы лежат в `ArtSource/Isatay/Audio/sfxmint/<slug>.mp3`, в таблице — оба SHA256.
Громкость клипов замерена (EBU R128): остальные в пределах −17…−27 LUFS, подняты только заметно тихие.
Импорт Unity дополнительно нормализует пик у моно-эффектов (Normalize).

| Файл | Звук | Источник | SHA256 (MP3) | Обработка |
|---|---|---|---|---|
| `sword_swing.mp3` | SwordSwing | [axe-swing-10](https://sfxmint.com/sounds/axe-swing-10) | `2391c6464eac2693b81e9825ae654c5fa2a40ab1b482fe936728fcf84066616c` |  |
| `sword_swing_2.mp3` | SwordSwing | [katana-07](https://sfxmint.com/sounds/katana-07) | `8e5067ae2cd370853ce8b07b865538df46557a896e7b53be3c9f041b16f8fc20` |  |
| `sword_hit.mp3` | SwordHit | [impact-sword-25](https://sfxmint.com/sounds/impact-sword-25) | `a80a6a2be6e60dd95c911d4862cad29022991dee72a5148762ec16de6335e25a` |  |
| `sword_hit_2.mp3` | SwordHit | [flesh-hit-06](https://sfxmint.com/sounds/flesh-hit-06) | `f97d37cbd8199e0ee716c69e58cfa590f3c7aaf075edf5f9e4dbd5db93fdfc76` |  |
| `sword_hit_3.mp3` | SwordHit | [arrow-impact-01](https://sfxmint.com/sounds/arrow-impact-01) | `0d59d0b7d26d1140fb18828f9e26c94677612896b11f4711ce73d19d2f8b7538` |  |
| `player_hurt.mp3` | PlayerHurt | [impact-punch-67](https://sfxmint.com/sounds/impact-punch-67) | `3e3c5de5c70b01ba8b40980a95deba3d87048681789b6d7a0ac45c5e238eb890` |  |
| `dash.mp3` | Dash | [ui-swipe-44](https://sfxmint.com/sounds/ui-swipe-44) | `978b2b3555a12a023eb77aadba2688074b9f6a347139ef6edb9446edf60199bb` |  |
| `soul_pickup.mp3` | SoulPickup | [gem-collect-03](https://sfxmint.com/sounds/gem-collect-03) | `61b5e9922d5c4811dac47b633c53c9cf147fa8cfb3a377e01e52a1dcbf2d9f4c` |  |
| `ui_click.mp3` | UiClick | [ui-click-40](https://sfxmint.com/sounds/ui-click-40) | `770c0791823c0ddbffdab3dbf1f9470a1367d2c290272472de7c8b7ebc9b03c7` |  |
| `ram_impact.mp3` | RamImpact | [giant-stomp-ground-impact](https://sfxmint.com/sounds/giant-stomp-ground-impact) | оригинал `73a36dba0da8230718f18a708f061ba2f11212227217a41ddad3c64222572c58`<br>файл `77ac93d8b44385bf4ce771150fe1777322856f85b1e17c47912f267ca0677790` | громкость `volume=12.2dB` (пик −13.7 → −1.8 dBFS) |
| `cross_impact.mp3` | CrossImpact | [energy-burst-11](https://sfxmint.com/sounds/energy-burst-11) | `5ecff92bf320d57f9da27695c679fdd382d33c5bd72683f70efe96ce7ceee838` |  |
| `sword_fall.mp3` | SwordFall | [downlifter-01](https://sfxmint.com/sounds/downlifter-01) | `09f1d658975c030e50fb3e4b6d0394319aea504dabe1417f7be66c47d5d7d549` |  |
| `ball_bounce.mp3` | BallBounce | [impact-bounce-15](https://sfxmint.com/sounds/impact-bounce-15) | оригинал `e3850218c5c8290a619a1b659acda555d699f1b2c43b1f11871bce646e00fd61`<br>файл `8fd818037d15796d974520e7a28df2fb79c0894eea2f6a4ebf63962ac3a3f52a` | «короче»: только первый отскок — `atrim=0:0.2, afade=t=out:st=0.160:d=0.04` |
| `ball_pop.mp3` | BallPop | [balloon-pop-06](https://sfxmint.com/sounds/balloon-pop-06) | `ff95e09697116232f85ab3f37b074cbfee96a005e197091a887a60f0fb2b18ec` |  |
| `stone_erupt.mp3` | StoneErupt | [earth-spell-07](https://sfxmint.com/sounds/earth-spell-07) | оригинал `8aa1856aeb6ca51a98990a90ec57c2a44600ef8df864bbf43e9c2f23e3a0b23b`<br>файл `493fff0b91e5297c5a135861243bfdebbe2b06452be77394d1e0362d6a08014e` | «короче»: `atrim=0:0.6, afade=t=out:st=0.450:d=0.15` |
| `stone_crumble.mp3` | StoneCrumble | [rock-break-01](https://sfxmint.com/sounds/rock-break-01) | `43058344a00f89b7dbd5e430e1102d3c5fe427d7846744ce73cd5c25657ca9e1` |  |
| `quake.mp3` | Quake | [earthquake-falling-stones-01](https://sfxmint.com/sounds/earthquake-falling-stones-01) | `49c86f83b493e1fc02bcfb33a7dcd35e8ab0494b1ce38bcdb57e1d44932046aa` |  |
| `shield_block.mp3` | ShieldBlock | [shield-block-02](https://sfxmint.com/sounds/shield-block-02) | оригинал `28ac915b5321f6b0d890b5b5e79fc5586c0f1279cabfd8b390f2168ea6da5c03`<br>файл `b6c79747c9163a0e7ce74ddca7add4e35bde9fc8fd39ee7857f327164a9e559a` | «меньше эха»: хвост срезан — `atrim=0:0.32, afade=t=out:st=0.220:d=0.1` |
| `boss_intro.mp3` | BossIntro | [war-horn-01](https://sfxmint.com/sounds/war-horn-01) | `780685e7e098f0903b17cf4f41e5eb21d663e2224e0192da9e9b73b7f1f0b4d9` |  |
| `boss_defeated.mp3` | BossDefeated | [impact-explosion-34](https://sfxmint.com/sounds/impact-explosion-34) | `c81d362cb07a84613a6613624f0aad25fd5b91a73ccd5ef89e3c13ae45e8ec99` |  |
| `super_beam.mp3` | SuperBeam | [laser-beam-01](https://sfxmint.com/sounds/laser-beam-01) | `72628a829c69b59324f632461c735f7283a2e4c7a62c6070eb63cd13bf9b825c` |  |
| `upgrade_chosen.mp3` | UpgradeChosen | [logo-reveal-04](https://sfxmint.com/sounds/logo-reveal-04) | `e20eee25cc04988dc1d4d29289cb037d382ecc3d100621726b190308405b1932` |  |
| `menu_open.mp3` | MenuOpen | [ui-modal-23](https://sfxmint.com/sounds/ui-modal-23) | `79e40ab345466da6aa89d1824eafe9356932418f841b341ef584d55ff8e36808` |  |
| `dice_roll.mp3` | DiceRoll | [impact-dice-roll-15](https://sfxmint.com/sounds/impact-dice-roll-15) | `63689396247f7c232ced93af946adedd282b6e042659b610b79f86a8ab95efc6` |  |
| `ambience_sky.mp3` | AmbienceSky | [blizzard-wind-02](https://sfxmint.com/sounds/blizzard-wind-02) | `682b010aa7ca395786119b847a0fe748f4ee8a2150119dcb39c8bbc4ca390c75` |  |
| `ambience_mine.mp3` | AmbienceMine | [horror-ambience-dark-81](https://sfxmint.com/sounds/horror-ambience-dark-81) | оригинал `7ea9adae432a5c4feb573489897eac1fc1d708335227d4da18084ef7842aa74f`<br>файл `bf247666a5b2ef79e4dc2128ea0951ff0455bc90e0cf9d1315ac553bb9943386` | громкость `volume=10.6dB` (пик −12.1 → −1.7 dBFS) |
| `slime_death.mp3` | SlimeDeath | [creature-death-05](https://sfxmint.com/sounds/creature-death-05) | `7097ff9f6088602cda8a452b92368c5add72ba0b2b2213567649c9f9dcc5ab86` |  |
| `slime_spit.mp3` | SlimeSpit | [mud-squelch-04](https://sfxmint.com/sounds/mud-squelch-04) | `9d4ab96852fd769682d66df9f977d1be674f346eaff8a7757dce2a6eb9bc19fa` |  |
| `spider_hiss.mp3` | SpiderHiss | [rattlesnake-04](https://sfxmint.com/sounds/rattlesnake-04) | `12d89db9152e92990b75efbcd298fabc07ec5155892ea54468137d4099f4c143` |  |
| `spider_skitter.mp3` | SpiderSkitter | [monster-movement-06](https://sfxmint.com/sounds/monster-movement-06) | `c1b8593202a5b7b6d78aa9cc0ec14e4845a7984d2ec3e6635697c3860d2194b4` |  |
| `egg_hatch.mp3` | EggHatch | [egg-crack-05](https://sfxmint.com/sounds/egg-crack-05) | `f09022ee813212d158fffcd15a3f51776763e0e7f3d53b22889a5f346ba59a70` |  |
| `ghost_whisper.mp3` | GhostWhisper | [ghost-moan-01](https://sfxmint.com/sounds/ghost-moan-01) | `f894ff5aee32a3228746831f75a33cdd0bf92ab6b36b23acf11e59397fb64a11` |  |
| `lift.mp3` | Lift | [stone-door-grind-03](https://sfxmint.com/sounds/stone-door-grind-03) | оригинал `a37d46d5bd9aa02ff5ee0e23e446071650133dd0dbadba37a6221aceba2cefd1`<br>файл `24cc960ab43c24b444424884f7ec9c4fe9125d3060f08260f8611ba7a3a9c729` | громкость `volume=15.2dB` (пик −16.7 → −1.8 dBFS) |
| `barrier_up.mp3` | BarrierUp | [magic-scifi-shield-40](https://sfxmint.com/sounds/magic-scifi-shield-40) | `95b390db735a560458dde53faaf2f6dc7c85aa2a0902ae9de1b15f5498909398` |  |
| `barrier_down.mp3` | BarrierDown | [ice-crack-15](https://sfxmint.com/sounds/ice-crack-15) | `cadf612959cb211f6e692c6682f72d2c9090cc3a3ab3d5e40a77c1ff2cdb5b9f` |  |
| `ambience_dungeon.mp3` | AmbienceDungeon | [cave-ambience-01](https://sfxmint.com/sounds/cave-ambience-01) | `949f514c625f572c1bd409b9780c4766cfdf303460e2942b9abe98caa287eeb1` |  |
| `shot.mp3` | Shot | [cartoon-poof-04](https://sfxmint.com/sounds/cartoon-poof-04) | оригинал `d3fa5a9b44fefe4f6eea9bd3e849c4b1f560f5072d2046e3a66ba6c1399b8f56`<br>файл `71111eff42c883e493a2e23a89cbcdff0e0ab07f9fddd4bef06304791e4185bb` | мягкий магический хлопок: `atrim=0.08:0.38, highpass=f=120, afade=t=out:st=0.2:d=0.1, mono, volume=15.3dB` (пик −1.8 dBFS) |
| `shot_impact.mp3` | ShotImpact | [retro-game-hit-02](https://sfxmint.com/sounds/retro-game-hit-02) | оригинал `2260eb1ec106cf0ee7db3e9bb01f00f07ace8018c3092dfe825d4de2c40dab2b`<br>файл `9c6747c09a41b1d1c96dd0b92a9c4c26fd4d0c21908ae93d08dbc6da03a2b8cb` | тихий файл: `atrim=0:0.2, afade=t=out:st=0.15:d=0.05, volume=21.6dB` |
| `player_death.mp3` | PlayerDeath | [magic-debuff-10](https://sfxmint.com/sounds/magic-debuff-10) | `605512df423d84750cf0700a45f480b86d114cf2c139764c9cf4644dc6890711` |  |
| `slime_hop.mp3` | SlimeHop | [cartoon-splat-01](https://sfxmint.com/sounds/cartoon-splat-01) | оригинал `cd00a5167c5fac2961ab7bf52569a978cf5a3480e1706337468e5b0dce6d5747`<br>файл `5a17acea33fa5f19648f6feac012432e719d10ff6add05171227a7575e8c6730` | тихий файл: `atrim=0:0.55, afade=t=out:st=0.4:d=0.15, volume=14.6dB` |
| `boss_rage.mp3` | BossRage | [horror-growl-11](https://sfxmint.com/sounds/horror-growl-11) | `5acf70a5473deb01cad3e3073a4de9ae8aa7ca8d238186f6c246d99288aebea5` |  |
| `victory.mp3` | Victory | [instrument-chime-bar-45](https://sfxmint.com/sounds/instrument-chime-bar-45) | `4e19efe0e2d46ebe0a6637745ad71e463e88f5ea5a274b6dc4561e2f9fb10ec8` |  |

«Бросок судьбы» (Tab, `SoulDiceRoll` Адилета): лоток выехал — `menu_open` тише и ниже; бросок — `dice_roll` (обрезается на 2 с настройкой `Cue.MaxLength`, сам файл не менялся);
выпавшее число — `soul_pickup` с тоном от числа (1–20), «20» — `victory`, «1» — `player_death`. Хук — `GameAudioHooks.UpdateDice` (фазы читаются через reflection).

## Сгенерированные звуки (не CC0)

Шаги сгенерированы SFXMint (ИИ, лицензия `LicenseRef-SFXMint-Generated`): можно использовать в своём проекте, в том числе коммерчески, но нельзя раздавать как отдельные звуковые файлы или в наборах. Заказ `ord_352117a96633251c51e98062`, промпт: «single soft footstep of a light boot on a stone dungeon floor, dry, short, no echo, no voice», 4 варианта по 0.5 с. Оригиналы (WAV) лежат в `ArtSource/Isatay/Audio/generated/`.

| Файл | Sfx | Оригинал | SHA256 оригинала | SHA256 файла |
|---|---|---|---|---|
| `footstep.mp3` | Footstep | `footstep-gen-2.wav` | `e92cb5d62c378a1ca8588d469a7e8e42d215ebae8df6535695529461acd800d8` | `02fcff03b8adeca52fcd90a1438709d8d30274d29c3ee3a9568163f0c993a929` |
| `footstep_2.mp3` | Footstep | `footstep-gen-3.wav` | `0d198792857e99c348e54bd679d54a6c1e42a3f127f065fbc50184507a974659` | `1341bd9a3ba276b34a9d01ccd257d874a151f293bf0d892f3258a2774e82db4f` |
| `footstep_3.mp3` | Footstep | `footstep-gen-4.wav` | `49fe2b7773afa7f95b33c4774ce0d36545bebdca3fb569f3e0b47f76aa75eb4f` | `003293f213682807eaa479f4018dbb16cb529c02ca19b56019f99525947d478d` |
| `footstep_4.mp3` | Footstep | `footstep-gen-1.wav` | `457c4e89818e64a8dfc71d6b1ab89fbaf4f0f46563126b2310f79e9ac96ec654` | `df10cba7b5759f0822fc69705ad1f07cb07d1c466cb33ef4c7b69b8b59add297` |

Обработка: `atrim=0:0.32, highpass=f=70, afade=t=out:st=0.24:d=0.08`, моно, пик −3 dBFS.
Шаги: каждые ~1.9 м пути (±20%), громкость 0.75–1.0, высота ±8%, вариант не повторяется подряд (`GameAudioHooks.UpdateFootsteps`).

## Музыка боя (не SFXMint)

SFXMint музыки не делает, поэтому боевая музыка синтезирована локально скриптом `ArtSource/Isatay/Music/render_battle_music.py`
(numpy, фиксированный seed — результат воспроизводится). Сторонних сэмплов и ИИ-генерации нет, файлы — собственная работа проекта.

`Resources/IsatayMusic/`: `battle_pad`, `battle_bass`, `battle_drums`, `battle_arp`, `battle_drums_hi`, `battle_lead` (петли по 26.1 с,
147 BPM, 16 тактов, ре минор, одинаковой длины — стартуют одним `PlayScheduled`), `stinger_start`, `stinger_victory`. Формат FLAC (без потерь),
Unity сжимает при импорте (`IsatayAudioImporter`: стерео, Vorbis в памяти).
Управляет слоями `BattleMusic.cs`: интенсивность боя (HP босса, фаза, урон по игроку) включает слои по порядку pad → bass → drums → arp → drums_hi → lead.
Перерендер: `python3 ArtSource/Isatay/Music/render_battle_music.py <папка>` и копия `*.flac` в `Resources/IsatayMusic/`.

## Отложено

- **Hint** (подсказка HUD) — по просьбе без звука: файл удалён, хук в `GameAudioHooks` убран (значение `Sfx.Hint` оставлено в каталоге).

- **SuperCharge** (заряд ульты) — «не то, в беклог»; подходящего звука в библиотеке пока не нашли.
