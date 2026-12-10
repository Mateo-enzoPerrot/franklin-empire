# Franklin : L'Empire

Mod **GTA V mode histoire** : Franklin monte son empire de gang à Los Santos.
Territoires, guerres de gangs, planques et labos dans de vrais bâtiments (on entre en poussant la porte), drogue, argent sale, missions, appli téléphone.

Fork de [Gang and Turf Mod](https://github.com/lucasvinbr/GTA5GangMod) de lucasvinbr (licence MIT, voir `LICENSE`).

> ⚠️ **Jamais GTA Online avec les mods actifs.** Lance `toggle-mods.bat` avant d'aller en ligne (il désactive aussi OpenIV.asi), et relance-le pour revenir aux mods.
>
> ⚠️ Fais une copie de tes sauvegardes (`Documents\Rockstar Games\GTA V\Profiles`) avant d'installer quoi que ce soit.

État : **en développement**. Beaucoup de choses ne sont pas encore testées en jeu.

---

## Ce qu'il faut avant

- GTA V **Legacy** (testé sur la version 1.0.3889, Epic Games)
- [ScriptHookV](http://www.dev-c.com/gtav/scripthookv/)
- [ScriptHookVDotNet v3](https://github.com/scripthookvdotnet/scripthookvdotnet/releases)
- [LemonUI](https://github.com/LemonUIbyLemon/LemonUI/releases) (version SHVDN3)
- [iFruitAddon2](https://www.gta5-mods.com/scripts/ifruitaddon2) (pour l'appli téléphone de l'Empire)
- [OpenIV](https://openiv.com/) avec **OpenIV.asi** installé (Tools → ASI Manager) et un dossier `mods`
- Un fichier `GTAV\args.txt` contenant `-nobattleye` (sinon BattlEye bloque les mods ; `toggle-mods.bat` le désactive pour GTA Online)

## Installer le mod

1. Dans l'onglet **Releases**, télécharge `FranklinEmpire_mod.zip`.
2. Décompresse-le **directement dans ton dossier `GTAV\`** (il contient `scripts\`, `gangModData\localization\` et `toggle-mods.bat`).
3. Installe les intérieurs (section suivante).
4. Lance le jeu en mode histoire : le mod crée ses fichiers de sauvegarde dans `gangModData\` au premier lancement.

## Les intérieurs (planques et labos)

**Le plus simple :** télécharge `FranklinEmpire_Interieurs.oiv` dans l'onglet **Releases**, puis dans OpenIV : Tools → Package Installer → choisis le fichier → Install → **« mods » folder**. Les 10 intérieurs sont déjà réglés (pas de murs invisibles).

Les intérieurs appartiennent à leurs auteurs, redistribués ici avec leur accord. Merci à eux ! Leurs pages d'origine (pour les soutenir, ou installer à la main la version **SP / Single Player** dans `mods`) :

| Lieu dans le mod | Gang au départ | Pack (nom du dossier) | Lien |
|---|---|---|---|
| QG de Strawberry | Families | `gcom_families_free` | [Davis Gang Interior](https://www.gta5-mods.com/maps/mlo-davis-gang-interior-add-on-fivem-sp) |
| Maison de Grove Street | Families | `gcom_ballas_gang` | [Ballas Gang House](https://www.gta5-mods.com/maps/mlo-ballas-gang-house-add-on-fivem-sp-damax_xy) |
| Sous-sol de Chamberlain | Families | `western_family` (FiveM converti, **pas dans le paquet**) | [Grove Street Gang Basement](https://www.gta5-mods.com/maps/mlo-grove-street-gang-basement) |
| QG des Vagos (Rancho) | Vagos | `pvagos` | [Vagos Hideout](https://www.gta5-mods.com/maps/mlo-vagos-hideout-add-on-sp-fivem-ragemp-alt-v) |
| Garage de Little Seoul | Kkangpae | `joes_small_tuner_sp` | [Small Tuner Little Seoul](https://www.gta5-mods.com/maps/mlo-small-tuner-little-seoul-ragemp-fivem) |
| Planque des Ballas (Vinewood) | Ballas | `jcstashhouse` | [JC's Stash House](https://www.gta5-mods.com/maps/mlo-jc-s-stash-house-fivem-sp) |
| Concession de Simeon | Mafia arménienne | aucun (jeu de base) | — |
| Bar des Lost (Paleto) | The Lost MC | `cclosp` | [Lost MC Bar Paleto](https://www.gta5-mods.com/maps/mlo-lost-mc-bar-paleto-bay-add-on-sp-fivem-altv) |

| Planque de Mirror Park | Marabunta | `mirrorpark_hideout` | [Mirror Park Hideout](https://www.gta5-mods.com/maps/mlo-mirrorpark-hideout-add-on-sp-fivem) |
| Avant-poste (Route 68) — labo | The Lost MC | `gang_hideout` | [Gang Outpost](https://www.gta5-mods.com/maps/gang-outpost-mlo-sp-fivem-alt-v) |
| Labo de meth caché (Grapeseed) | Rednecks | `secret_meth` | [Secret Meth Lab](https://www.gta5-mods.com/maps/mlo-secret-meth-lab-addon-sp-fivem) |
| Labo de beuh caché | personne | `hid_weed_lab` | [Hidden Weed Lab](https://www.gta5-mods.com/maps/hidden-weed-lab-mlo-fivem-sp-altv) |
| Labo de coke de Murrieta | Vagos | `dvdcoke` (**pas dans le paquet**) | [Enhanced Coke Lab](https://www.gta5-mods.com/maps/mlo-enhanced-coke-lab-sp-fivem-dvd6789) |
| Usine de la grotte | Mafia arménienne | `nr` (**pas dans le paquet**) | [Secret Drug Factory](https://www.gta5-mods.com/maps/mlo-secret-drug-factory-gta5-fivem-mrtrue) |
| Ferme de la Route 68 | Ballas | `iak_drugfarm_sp` (**pas dans le paquet**) | [Drug Farm](https://www.gta5-mods.com/maps/mlo-drugfarm-add-on-fivem) |
| Ferme de beuh de La Mesa | Marabunta | `zqweedfarm` (**pas dans le paquet**) | [Weed Farm](https://www.gta5-mods.com/maps/mlo-weed-farm-add-on-sp-fivem) |
| Atelier de Sandy Shores | Kkangpae | `gcom_sandy_workshop` (**pas dans le paquet**) | [Sandy Shores Workshop](https://www.gta5-mods.com/maps/mlo-sandy-shores-workshop-add-on-fivem-damax_xy) |

**Important :**
- Dans le `setup2.xml` de chaque pack, mets `<order value="100" />` (au lieu de 2). Sinon les DLC de Rockstar remettent des murs invisibles dans les portes.
### Lieux ajoutés le 10/12 (soir) — intérieurs gratuits, convertis pour le solo
Uniquement des mappings (aucun lieu de l'histoire). Les intérieurs FiveM se convertissent avec `tools/RpfPack` (voir plus haut).

| Lieu | Gang au départ | Source |
|---|---|---|
| Clinique de beuh de Legion (labo) | Families | [Legion Weed Clinic](https://www.gta5-mods.com/maps/mlo-legion-weed-clinic) — dossier `int_weed` |
| Boutique de Mission Row (labo) | aucun | [Weed Shop](https://www.gta5-mods.com/maps/weedshop-sp-fivem) — dossier `weedshop` (sans `v_res_picture_frame.yft`) |
| Planque de Morningwood (QG) | Mafia arménienne | [Small Hideout](https://forum.cfx.re/t/mlo-small-hideout-free/5401721) — `fe_smallhideout` |
| Maison de Harmony (QG) | Rednecks | [mlo_drugshuis](https://github.com/Yours-Truely/mlo_drugshuis) — `fe_drugshuis` |
| Planque du hacker | Kkangpae | [Hacker Hideout](https://forum.cfx.re/t/mlo-hacker-hideout-free/5405206) — `fe_hacker` |
| Safe house d'Alta | Ballas | [safe_house_mlo](https://github.com/Bazsi0513/safe_house_mlo) — `fe_safehouse` |
| Labo de la côte (Paleto) | The Lost MC | [AceMaps MethLab](https://github.com/AceMaps/MethLab) — `fe_acemeth` |
| Entrepôt de Palmer-Taylor (labo) | Ballas | [Small Warehouse](https://forum.cfx.re/t/free-mlo-small-warehouse/5145185) — `fe_smallwarehouse` |

Ces packs ne sont **pas dans le paquet** (pas d'accord de redistribution) : télécharge-les aux liens ci-dessus.
- **N'installe pas** « 4x Drug Lab » ni « Enhanced Coke Lab » (plantage vers La Mesa), ni « Secret Mafia Base » (sa map ne se charge pas en solo), ni « Biker Mechanics Paleto » (remplace ~150 textures du DLC Bikers et entre en conflit avec le bar des Lost : bugs de textures).
- Pour tout vérifier : appli Empire du téléphone → « Test : vérifier tous les lieux », puis lis `gangModData\Audit_lieux.txt`.
- Un intérieur manquant n'empêche pas le jeu de marcher : la planque reste juste inaccessible.

## Convertir un intérieur FiveM pour le mode histoire

`tools\RpfPack` crée un pack solo (`dlc.rpf`) à partir des fichiers d'un intérieur FiveM (dossier `stream`) :

1. Prépare un dossier : `content.xml` + `setup2.xml` (copiés d'un pack qui marche, avec le nouveau nom), puis
   `x64\levels\gta5\<nom>.rpf\` (les `.ydr .ybn .ytd`) et `x64\levels\gta5\<nom>_metadata.rpf\` (les `.ymap .ytyp _manifest.ymf`).
2. `dotnet run --project tools\RpfPack -- build <dossier> dlc.rpf`
3. Mets `dlc.rpf` dans `mods\update\x64\dlcpacks\<nom>\` et ajoute `<Item>dlcpacks:/<nom>/</Item>` à `update.rpf\common\data\dlclist.xml`.

`RpfPack inspect <fichier.rpf>` liste le contenu d'une archive.

## Compiler le mod

1. Installe le [.NET SDK](https://dotnet.microsoft.com/download) (8 ou plus récent).
2. Copie `ScriptHookVDotNet3.dll` et `LemonUI.SHVDN3.dll` (depuis ton dossier GTA) dans `libs\`.
3. Lance :
   ```
   dotnet build FranklinEmpire.csproj -c Release
   ```
4. Le fichier sort dans `bin\Release\FranklinEmpire.dll`.

## Participer

- **Un bug ?** Ouvre une *Issue* : dis ce que tu faisais, où sur la carte, et joins `GTAV\GangAndTurfMod.log` et `GTAV\gangModData\EmpireMap_verification.txt`.
- **Une modif ?** Fais un *fork*, une branche, puis une *Pull Request*. Teste en jeu avant.
- Règle pour les planques : uniquement des intérieurs où **on entre en poussant une vraie porte**, placés sur **leur propre bâtiment**. Les intérieurs FiveM marchent aussi s'ils sont convertis en pack solo.

## Où est quoi

- `src\empire\` : tout ce qui est propre à « L'Empire » (carte, planques, labos, animations, missions…)
- `src\empire\EmpireMap.cs` : la liste des planques, labos et intérieurs
- `src\` (le reste) : le Gang and Turf Mod d'origine, modifié
- `localization\` : les textes (à mettre dans `GTAV\gangModData\localization\`)
- `FranklinEmpirePhone\` : l'appli téléphone (projet séparé, utilise ScriptHookVDotNet2 et iFruitAddon2 ; copie leurs DLL dans `FranklinEmpirePhone\libs\` pour compiler)
