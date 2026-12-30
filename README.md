# transMOGGED

Transmog (short for transmogrification) is a video game feature that lets you change the visual appearance of your equipment without altering its combat stats, attributes, or set bonuses.

Mog EVERYONE with your new transmogged gear. Or your pal, because it works with Fika.

![Four outfits](imageExamples/outfits.webp)

*Same gear in all four. The one on the left is what I'm really wearing.*

Right click an item in your stash, pick **Transmog**, pick a look, press **Apply**.

Works on gun parts, magazines, iron sights and gear. Gear can be hidden too. Adds nothing to the server, so it won't clash with item mods.

![Changing a helmet and a mask](imageExamples/gear.webp)

![Changing gun parts](imageExamples/gun.webp)

## Install
SPT 5.0 and 4.1.x, each with its own zip. The 5.0 one ends in `-spt5`. Client only, no server part.

1. Download the zip.
2. Extract it into your SPT folder.

To update, extract over the old one. To remove, delete `BepInEx\plugins\transMOGGED`. Your looks are saved in that folder, so they go with it.

## Use
- **Original** puts an item back.
- **Hide** takes gear off your character. It still works.
- Set **Swap icons key** in F12, then hold it in the inventory to swap the icons.
- Helmet parts (NVGs, mounts, ear chops, face shields) can be transmogged or hidden on their own. Protection and vision stay the real item's.

Scopes, lights and the gun itself can't be changed. Suppressors only look like suppressors. Magazines only look like magazines of the same size and caliber.

### SPT 5.0
- **Apply to** in the picker says what gets the look:
  - **This item**: only that one. It goes before a slot's look.
  - **This slot**: whatever you put in that slot, in raid too, as long as the look fits. For a gun part it's that slot on every gun of the same kind.
  - **All magazines**: every magazine the look fits, also ones you loot.
- The picker only offers looks of items you've examined. The rest are silhouettes with the name blacked out. Press **Show all** to see and use those too.
- A violet outline means the look is on that item. Violet corners mean it comes from the slot, or is on all magazines. Hold the mouse on the edge to see the look.

![Marks on transmogged gear](imageExamples/marks.webp)

![Discovered only and Show all](imageExamples/discovered.webp)

### SPT 4.1
- Looks stay with the slot. Swap your helmet or rig mid raid and the new one gets the look the old one had, as long as it fits.
- Pick a look for one magazine and every magazine it fits gets it.
- Hover the violet tag to see the look.

## Fika
Everyone with the mod sees each other's looks. The host needs it too, headless included. Players without it see the real items.

![Lobby](imageExamples/Recording%202026-10-30%20230437.webp)

## Settings
Press **F12** in game.

| Setting | What it does |
| --- | --- |
| Enabled | Turns all looks on or off. Your picks are kept. |
| Show other players looks | Shows looks from other players in Fika. |
| Mark transmogged items | Shows the violet outline or corners (5.0) or the violet tag (4.1). |
| Menu style | Integrated matches the game. Spotlight is the bigger violet style. |
| Inventory icons | Show the real item or the look. |
| Swap icons key | Hold it in the inventory to see the other icon. Off until you set a key. |
| Discovered items only | 5.0. What the picker opens on. Turn it off to always open on Show all. |
| Looks follow | 4.1. Slot means whatever you put in that slot shows its look, in raid too. Item means a look stays on its one item. |
| One look for all magazines | 4.1. One pick covers every magazine it fits. Turn it off to do them one by one. |
| Examined items only | 4.1. Only offers looks of items you've examined. |

Each type of gun part and gear can be turned off if you don't want it. Barrels are off by default, as they move the muzzle.

## Building
One codebase for both. Needs the .NET 10 SDK and a Fika for the SPT you build for. For 5.0, start the game once first so BepInEx makes its `interop` folder.

```
dotnet build transMOGGED/transMOGGED.csproj -c Release -p:Spt=5.0 -p:SPTPath="D:\SPT5"
dotnet build transMOGGED/transMOGGED.csproj -c Release -p:Spt=4.1 -p:SPTPath="D:\SPT4"
```

What only one version has is in `#if SPT5` / `#if SPT41`, or in a file ending in `.Spt5.cs` / `.Spt41.cs`.

## Issues
Please report issues on [GitHub issues](https://github.com/MrFums/transMOGGED/issues).
