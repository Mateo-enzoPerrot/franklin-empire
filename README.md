# Franklin : L'Empire

Mod **GTA V mode histoire** : Franklin monte son empire de gang à Los Santos.
Territoires, guerres de gangs, planques et labos dans de vrais bâtiments (on entre en poussant la porte), drogue, argent sale, missions, appli téléphone.

Fork de [Gang and Turf Mod](https://github.com/lucasvinbr/GTA5GangMod) de lucasvinbr (licence MIT, voir `LICENSE`).

> ⚠️ **Jamais GTA Online avec les mods actifs.** Lance `toggle-mods.bat` avant d'aller en ligne (il désactive aussi OpenIV.asi), et relance-le pour revenir aux mods.
>
> ⚠️ Fais une copie de tes sauvegardes (`Documents\Rockstar Games\GTA V\Profiles`) avant d'installer quoi que ce soit.

État : **en développement**. Beaucoup de choses ne sont pas encore testées en jeu.

---

## Installer (une seule commande)

Il te faut **GTA V Legacy** (pas Enhanced ; testé sur la version 1.0.3889, Epic Games) et [OpenIV](https://openiv.com/) installé une fois :
dans OpenIV, ouvre GTA V puis **Tools → ASI Manager → OpenIV.ASI → Install**, et accepte de créer le dossier `mods`.

Ferme GTA V et OpenIV. Ouvre **PowerShell** (touche Windows, tape `powershell`, Entrée), colle cette ligne et appuie sur Entrée :

```powershell
irm https://raw.githubusercontent.com/Mateo-enzoPerrot/franklin-empire/main/install.ps1 | iex
```

Lance ensuite le jeu en **mode histoire** : le mod crée ses fichiers dans `gangModData\` au premier lancement.

**Ce que fait la commande :**

1. elle trouve ton dossier GTA V (Epic, Steam ou Rockstar) ;
2. elle copie tes sauvegardes dans `Documents\FranklinEmpire_sauvegardes\` ;
3. elle installe ce qui manque : ScriptHookVDotNet, LemonUI, iFruitAddon2 et `args.txt` (`-nobattleye`) ;
4. elle installe le mod et ses textes ;
5. elle installe les 13 intérieurs dans le dossier `mods` (les fichiers d'origine du jeu ne sont pas modifiés).

Les mods que tu as déjà sont gardés tels quels. **Pour mettre à jour, relance la même commande.**

**Les deux fois où elle peut te demander de l'aide :**

- **ScriptHookV** : son auteur interdit de le redistribuer. S'il te manque, la page s'ouvre : télécharge le zip, puis appuie sur Entrée.
- **Intérieurs** : si ton dossier `mods` ne contient pas encore `update\update.rpf`, elle te donne le fichier `.oiv` à installer avec OpenIV (Tools → Package Installer → Install → **« mods » folder**).

### Si ça ne marche pas

| Message | Solution |
|---|---|
| `GTA5.exe introuvable` | Colle le chemin du dossier qui contient `GTA5.exe` quand on te le demande. |
| `Pas le droit d'ecrire` | Relance PowerShell avec clic droit → **Exécuter en tant qu'administrateur**. |
| `Ferme GTA V et OpenIV` | Ferme les deux, puis relance la commande. |

Depuis une copie du dépôt, tu peux aussi choisir le dossier, ou sauter les intérieurs (200 Mo) :

```
powershell -ExecutionPolicy Bypass -File install.ps1 -GtaPath "D:\Jeux\GTAV" -SansInterieurs
```

### Installer à la main

1. Installe [ScriptHookV](http://www.dev-c.com/gtav/scripthookv/), [ScriptHookVDotNet](https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases) (version *nightly*), [LemonUI](https://github.com/LemonUIbyLemon/LemonUI/releases) (SHVDN3) et [iFruitAddon2 **2.1.0**](https://github.com/Bob74/iFruitAddon2/releases/tag/v2.1.0) (pas la 3.x).
2. Crée un fichier `GTAV\args.txt` contenant `-nobattleye` (sinon BattlEye bloque les mods).
3. Dans l'onglet **Releases**, décompresse `FranklinEmpire_mod.zip` **directement dans ton dossier `GTAV\`**.
4. Télécharge `FranklinEmpire_Interieurs.oiv` et installe-le avec OpenIV : Tools → Package Installer → Install → **« mods » folder**.

## Les intérieurs (planques et labos)

Les intérieurs appartiennent à leurs auteurs, redistribués ici avec leur accord. Merci à eux ! Leurs pages d'origine (pour les soutenir, ou installer à la main la version **SP / Single Player** dans `mods`) :

| Lieu dans le mod | Gang (provisoire) | Pack (nom du dossier) | Lien |
|---|---|---|---|
| QG de Strawberry | Families | `gcom_families_free` | [Davis Gang Interior](https://www.gta5-mods.com/maps/mlo-davis-gang-interior-add-on-fivem-sp) |
| Maison de Grove Street | Families | `gcom_ballas_gang` | [Ballas Gang House](https://www.gta5-mods.com/maps/mlo-ballas-gang-house-add-on-fivem-sp-damax_xy) |
| Motel de Davis | Families | `adis_crips_sp` | [Crips Gang Motel](https://www.gta5-mods.com/maps/mlo-crips-gang-motel-add-on-sp-fivem) |
| QG des Vagos (Rancho) | Vagos | `pvagos` | [Vagos Hideout](https://www.gta5-mods.com/maps/mlo-vagos-hideout-add-on-sp-fivem-ragemp-alt-v) |
| Garage de Little Seoul | Kkangpae | `joes_small_tuner_sp` | [Small Tuner Little Seoul](https://www.gta5-mods.com/maps/mlo-small-tuner-little-seoul-ragemp-fivem) |
| Planque des Ballas (Vinewood) | Ballas | `jcstashhouse` | [JC's Stash House](https://www.gta5-mods.com/maps/mlo-jc-s-stash-house-fivem-sp) |
| Base des docks | Mafia arménienne | `sd2` | [Secret Mafia Base](https://www.gta5-mods.com/maps/mlo-secret-weed-plantation-secret-mafia-base-fivem-addon-sp) |
| Bar des Lost (Paleto) | The Lost MC | `cclosp` | [Lost MC Bar Paleto](https://www.gta5-mods.com/maps/mlo-lost-mc-bar-paleto-bay-add-on-sp-fivem-altv) |
| Caravane de l'Alamo | Rednecks | `brunx_casa_village` | [House Meth Lab](https://www.gta5-mods.com/maps/mlo-house-meth-lab) |
| Planque de Mirror Park | Marabunta | `mirrorpark_hideout` | [Mirror Park Hideout](https://www.gta5-mods.com/maps/mlo-mirrorpark-hideout-add-on-sp-fivem) |
| Avant-poste (Route 68) — labo | The Lost MC | `gang_hideout` | [Gang Outpost](https://www.gta5-mods.com/maps/gang-outpost-mlo-sp-fivem-alt-v) |
| Labo de meth caché (Grapeseed) | Rednecks | `secret_meth` | [Secret Meth Lab](https://www.gta5-mods.com/maps/mlo-secret-meth-lab-addon-sp-fivem) |
| Labo de beuh caché | personne | `hid_weed_lab` | [Hidden Weed Lab](https://www.gta5-mods.com/maps/hidden-weed-lab-mlo-fivem-sp-altv) |

**Important :**
- Dans le `setup2.xml` de chaque pack, mets `<order value="100" />` (au lieu de 2). Sinon les DLC de Rockstar remettent des murs invisibles dans les portes.
- **N'installe pas** « 4x Drug Lab » ni « Enhanced Coke Lab » : ils font planter le jeu vers La Mesa.
- Un intérieur manquant n'empêche pas le jeu de marcher : la planque reste juste inaccessible.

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
