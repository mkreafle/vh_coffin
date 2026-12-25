# CoffinChest

A Valheim mod that adds a coffin you can build. When you die, your items go to your coffin instead of a tombstone. It also lets you craft and build with materials from nearby chests, and put your items away in them with one button. Tamed animals can eat from chests you choose.

| | |
| --- | --- |
| Build with | Hammer, Furniture tab, near a workbench |
| Cost | 10 wood, 1 greydwarf eye |
| Limit | One per character |
| Storage | 1000 stacks |

## When you die

Everything a tombstone would have held is moved to your coffin, however far away it is. A tombstone appears for a second or two while that happens, and a message after you respawn tells you where your items are.

Open your coffin and click **Take all** to get everything back in the inventory slots it was in, as with a tombstone. If something else is in a slot by then, the item goes to a free one. You need to equip your gear again yourself.

You get a normal tombstone, and a warning, if:

- you have no coffin
- your coffin doesn't have room for everything; nothing is moved in that case
- the coffin can't be reached, for example because someone keeps it open for a minute

You can also use the coffin as an ordinary chest. It shows more rows as it fills up. Only the player who built it can open it. Like any chest, it can still be broken by monsters or other players, and then drops its contents.

To move your coffin, empty it, remove it and build a new one. It can't be removed with the Hammer while it has anything in it.

## Storing and sorting

| Do this | To |
| --- | --- |
| Press **`` ` ``** (the **~** key, above Tab), or click **Store nearby** | Put your items into chests within 64 m that already hold the same item, nearest first |
| Press **H**, or click **Restock** | Fill the slots you marked for restocking from chests within 64 m |
| Click **Rules** | Choose what the open chest is for (see below) |
| Click **Sort** | Sort your inventory and combine stacks |
| Click **Sort chest** | Sort the open chest |
| Pick up an item, then click **Trash** | Delete it, after confirming |
| **Alt + click** an item | Change its slot's mark: locked, then restock, then none |

The buttons are on the inventory screen.

- Your hotbar row, equipped items and marked slots are never stored or sorted. The game's own **Place stacks** button leaves marked slots alone too.
- **Store nearby** and **Restock** skip coffins, carts, ships, chests you can't access, and chests another player has open.
- **Locked** slots (orange) are left alone.
- **Restock** slots (blue) are left alone too, and **Restock** fills them. They remember their item, so they are refilled even after you use the last one. If something else ends up in the slot, it isn't restocked. Only items that stack can be restocked, and restocking stops before you are carrying too much.
- Marks belong to the slot and are saved with your character.

## Crafting and building from chests

Crafting, upgrading and building use materials from chests within 64 m as well as your inventory. Your own items are used first, then the nearest chest. The amounts you need turn red only if you and those chests together don't have enough.

- Coffins, carts, ships, chests you can't access, and chests another player has open are never used.
- Slot marks don't apply here: crafting can use items in your marked slots, as it does without the mod.
- In multiplayer, you may be told to try again if another player's game was the last to control a chest. Nothing is used up when that happens.
- Repairing doesn't take from chests.

### Fuel

Press or hold **E** on a fire, torch, smelter, oven or shield generator to add fuel as usual. If you aren't carrying any, it comes from the nearest chest that has some. Nothing is refuelled by itself, and food and ore still have to come from your inventory.

This works alongside mods that make fires burn for free, such as EternalFires. Fuel is only taken when the game asks for it, so anything those mods keep lit uses nothing from your chests.

### Chest rules

Open a chest and click **Rules** to choose what **Store nearby** puts in it, even while it is empty. Pick categories such as wood or food, up to 16 specific items, or both.

- A chest with rules gets only what they list. Chests without rules work as before: they get more of what they already hold.
- Chests listing specific items are filled first, then chests with categories, then chests without rules. **Anything else** takes whatever is left.
- Rules never stop you from putting something in by hand, and crafting, fuel and restocking can use any chest.
- Rules belong to the chest, so everyone shares them. Look at a chest to see them.

## Feeding animals

Open a chest, click **Rules** and turn on **Tamed animals eat from this chest**. Hungry tamed animals within 64 m then eat from it, one item at a time, whenever it holds something they like.

- Only chests you mark are used, and looking at a chest shows whether it is marked. Coffins, carts and ships can't be marked.
- Animals don't walk to the chest, so it can stand outside their pen.
- They eat food on the ground first if they can reach it, and nothing from a chest that someone has open.
- Fed animals breed, up to the game's usual limits.
- Wild animals don't eat from chests, so taming still needs food on the ground.
- As without the mod, animals only eat while a player is near enough for the game to load them.

## Settings

These are in `BepInEx/config/mkreafle.coffinchest.cfg` on each player's computer.

| Section | Setting | Default | |
| --- | --- | --- | --- |
| `Store nearby` | `Key` | `BackQuote` | The **~** key. Use another key name, such as `H`, or `None` to turn the hotkey off |
| `Store nearby` | `Range` | 64 | 1-64 metres |
| `Store nearby` | `IncludeHotbar` | false | Also store items from the hotbar row |
| `Restock` | `Key` | `H` | `None` turns the hotkey off. Uses the `Store nearby` range |
| `Craft from chests` | `Enabled` | true | Use nearby chests for crafting and building |
| `Craft from chests` | `Fuel` | true | Also take fuel from nearby chests |
| `Craft from chests` | `Range` | 64 | 1-64 metres |
| `Animal feeding` | `Enabled` | true | Let tamed animals eat from marked chests |
| `Animal feeding` | `Range` | 64 | 1-64 metres, from the animal to the chest |

In multiplayer, the animal feeding settings that count are those of the player whose game controls the animal, usually someone near it.

64 m is as far as the game reliably keeps chests loaded. On the lowest simulation distance setting that can be as little as 32 m, and chests beyond the loaded area are skipped.

PhValheim resets this folder whenever a world is updated. To keep your changes, set them as a custom config for the mod in the PhValheim admin.

## Install

The mod must be installed on **the server and every client**.

- **PhValheim:** add the mod to a world with both the Server and Client switches on, then click Update.
- **Manually:** install [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/), then put `CoffinChest.dll` in `BepInEx/plugins/`.

> **Before you remove this mod, empty your coffins.** Valheim permanently deletes objects it doesn't recognise, so loading a world without the mod destroys its coffins and everything in them.

## Build

### With Hugin's Vibes (PhValheim)

1. In the PhValheim admin, open **Hugin's Vibes** and choose **+ Import**.
2. Enter this repository's URL.
3. Open the imported Vibe and build it.

The Build Pak must be installed and the game assemblies harvested first; both are in Vibes Settings.

### Elsewhere

You need the .NET SDK:

```
dotnet build -c Release -p:VibesLibs=/path/to/libs -p:VibesPak=/path/to/pak
```

- `VibesLibs` is a folder holding the DLLs from the game's `Managed` folder.
- `VibesPak` is a folder containing `bepinex/BepInEx.dll` and `bepinex/0Harmony.dll`.

The result is `bin/Release/net472/CoffinChest.dll`. Game files are not included in this repository.
