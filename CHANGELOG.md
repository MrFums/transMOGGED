# Changelog

## 1.2.1

SPT 4.1:

- Added Apply to in the picker: this item, this slot or all magazines
- Added silhouettes for looks of items you haven't examined, with a Show all button
- Added a Discovered items only setting (General tab, on by default)
- Added a No matches message when a search finds nothing (Integrated style)
- Changed the violet tag to a violet outline, or violet corners when the look comes from the slot or is on all magazines
- Changed Esc to close the picker and leave the inventory open
- Fixed Original on a stash item not clearing the look from its slot
- Removed the Looks follow, One look for all magazines and Examined items only settings, the picker does that now

SPT 5.0:

- Changed the version number to match 4.1, nothing else

## 1.2.0

- Fika: other players see it when your looks change mid raid.

SPT 5.0:

- Works on SPT 5.0. The 4.1 version won't load there and this one won't load on 4.1.
- The picker has "Apply to": this item, or this slot. A slot's look goes on whatever you put in it, in raid too. Loot a better helmet, put it on, and it gets the look if it fits. Take it off again and it looks like itself. This replaces "Looks follow" in F12.
- For magazines it's this item or all magazines. All means every magazine the look fits, including ones you loot.
- The picker only offers looks of items you've examined, the rest are silhouettes. Press "Show all" to see and use those too.
- Esc closes the picker and leaves the inventory open.
- New mark on transmogged items. It's a violet outline now, or violet corners when the look comes from the slot. The old tag covered the top left corner.

SPT 4.1:

- Looks stay with the slot in raid now. Loot a better helmet, put it on, and it gets the look your old one had, if it fits. Same for rigs, armor, gun parts and so on. Take it off again and it looks like itself.
- One look for all magazines. Pick it on one and every magazine it fits gets it, including ones you loot. If you'd rather do them one by one, turn off "One look for all magazines" in F12.

## 1.1.1

- Hidden gear stays hidden on AI teammates (PIT FireTeam) and other bots in raid. Before, it showed again as soon as they came into view.
- Hidden gear stays hidden on other players and their bodies in Fika.
- Fixed "Couldn't add the mod bones ... stack overflow" warnings when a raid loads. Loose mounts in the loot made the mod loop forever.
- A helmet's mods sit where the real helmet has them, even when the look has a spot of the same name for something else. Before, a FAST's RAC headset on a coyote Exfil look hung where the Exfil's face shield goes.

## 1.1.0

- Helmet parts can be transmogged or hidden: NVGs, thermals and their mounts, ear pieces and face shields. Each only looks like its own sort, and only what fits its slot. Protection, night vision and the face shield's glass stay the real item's. Turn it off in F12 under Gear > Helmet parts.
- Gear with mods on it, like a helmet with an NVG mount, ear chops or a face shield, can take any look of its kind. The mods stay on, where the real item has them. Before, it only offered looks with a spot for every mod, and a mod with no spot on the look was left off.
- AI teammates from PIT FireTeam show the looks of gear you gave them in raid, hidden gear included. The teammate loadout screen has Transmog in the item menu.
- Your portrait on the trader screens shows your looks.
- Alt no longer swaps icons. Set your own key in F12 (Swap icons key). It's off until you do.
- Camo And Stickers: look icons show the item's paint, and hidden gear no longer leaves its paint floating on your character.

## 1.0.0

First release.

- Transmog gun parts, magazines, iron sights and gear. Only the model changes. The item and its stats stay the real ones.
- Hide gear from your character. It still works, and other players with the mod see it hidden too.
- A violet tag marks transmogged items. Hover it to see the look.
- Hold Alt in the inventory to swap icons between the real item and the look. Inventory icons in F12 sets which one shows by default.
- Looks follow in F12. Slot (default): a plain item in the same slot takes the look. Item: a look stays on its one item.
- WTT Pack n Strap belts can be transmogged when that mod is installed.
- Fika: players running the mod see each other's looks. Loaded only when Fika is installed.
- Examined items only in F12, off by default: only offer looks of items you've examined.
- Two menu styles in F12: Integrated and Spotlight.
