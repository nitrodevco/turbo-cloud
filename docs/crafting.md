# Crafting

A crafting table turns furni from its owner's inventory into other furni. This page says which
furni are tables, where their recipes come from, how a hotel edits them and what a craft counts
towards.

## How a table works

A table is a floor furni on the `crafting` logic (`FurnitureCraftingLogic`), the client's
`furniture_crafting_gizmo`. Double-clicking one opens the client's crafting window, which talks to
the table through five packets:

| The client sends | The table answers |
|---|---|
| `GetCraftableProducts` (the window opened) | `CraftableProducts`: the listed recipes, and every furni class any of its recipes takes |
| `GetCraftingRecipe` (a recipe picked) | `CraftingRecipe`: what the recipe takes |
| `Craft` (a listed recipe) | `CraftingResult`, then the inventory's "list changed" |
| `GetCraftingRecipesAvailable` (the mixer changed) | `CraftingRecipesAvailable`: whether the mix is a secret recipe, and how many others it is part of |
| `CraftSecret` (the mixer crafted) | `CraftingResult`, then the inventory's "list changed" |

- **Anyone may look; only the table's owner crafts**, from their own inventory
  (`crafting.btn.notowner`). Rented furni are never ingredients.
- **A listed recipe** shows in the table's list. **A secret recipe** is found only by putting its
  exact ingredients in the mixer.
- **A craft uses all its ingredients up together, or none**, then gives the product. If the
  product cannot be given, the ingredients are given back. Each is an asset movement with the
  cause `use.crafting` ([Asset movements](movements.md)).
- A failed craft is answered too (`CraftingResult` with no product): the client waits on its
  progress bar otherwise.

## Recipes

A table's recipes are the `crafting` section of its definition's extra data (`CraftingData`):

```json
{
  "crafting": {
    "recipes": [
      {
        "code": "ranch_c26_plot",
        "product": "ranch_c26_plot",
        "ingredients": [{ "furni": "ranch_c26_plotsmall", "amount": 2 }]
      },
      {
        "code": "hidden_throne",
        "product": "throne",
        "secret": true,
        "achievement": "Chef",
        "ingredients": [{ "furni": "plank" }, { "furni": "gold_bar" }]
      }
    ]
  }
}
```

| Field | What it is |
|---|---|
| `code` | What the client asks for the recipe by. Unique within the table. |
| `product` | The classname of the furni it makes, floor or wall. |
| `productCode` | The product code the client names the product by; the classname when left out. |
| `secret` | Found in the mixer instead of listed. |
| `achievement` | An achievement a craft of it counts towards, besides the two every craft does. |
| `ingredients` | Furni classnames, each with an `amount` (1 when left out). |

In the admin panel, a definition on the `crafting` logic has a recipe editor under **Behaviour**
(Game data, Furniture); the raw JSON stays editable below it.

### Habbo's recipes

Habbo publishes its recipes nowhere, and they are not in the furni data. The ones Turbo ships
(`FurnitureCraftingDefaults`) are those Habbolytics lists for the .com hotel
(<https://habbolytics.com/en/discover/crafting>, read 2026-12-17): 767 recipes on 53 tables, from
the 2015 Habbocalypse Crafting Altar to the 2026 Survivalist Crafting Table. Every product and
ingredient in them is a furni of the furni data.

That list does not say which recipes are secret, so all 767 are listed ones. Mark a recipe
`secret` in the editor to hide it.

A table gets its recipes when the furni library imports it from Habbo, or when its logic is fixed
([Gamedata](gamedata.md#what-a-furni-does)). A definition is known to be a table by its classname
or by the client logic its asset file names. A table that already holds a `crafting` section
keeps it: a hotel's changes are never replaced. A [pack](packs.md#furniture-behaviours) can bring
recipes for a table of its own, or others for one of Habbo's.

### From a Morningstar hotel

The [import](importing.md) reads `crafting_altars_recipes`, `crafting_recipes` and
`crafting_recipes_ingredients` for the tables it creates: each enabled recipe under its
`product_name`, with its reward and ingredients by classname, its `secret` flag and its
`achievement`. A recipe whose reward or an ingredient is no furni is left out and reported. A
limited recipe comes across without its limit, also reported: Turbo's recipes have none. One of
Habbo's tables with no recipes in the source gets Habbo's.

## Achievements

A successful craft by a player records facts on `crafting.crafted`
([Achievements](achievements.md)), one per achievement, the value its name in lower case:

| Fact value | When | Badge text |
|---|---|---|
| `atcg` | a listed recipe crafted | "For getting %roman% non-secret recipe items using a crafting table." |
| `atcgsecret` | a secret recipe crafted | "For getting %roman% secret recipe items using a crafting table." |
| the recipe's `achievement` | a recipe that names one | "For making %limit% clothing items using the Toolbot crafting table." (`Tokyo`) |

The `habbo-achievements` pack ([Achievements](achievements.md#the-habbo-pack)) binds the 12 published records of the `crafting` category to that source by name.
The ten campaign records are named by the stock recipes of the table their badge text names
(`Chef` the Combi Stove, `victailor` the Tailor's Sewing Machine, `ffusion` the Fusion Jar,
`Tokyo` the Toolbot, `wintercity` the Nutcracker, `Festival` the Artisan Sewing Box, `Suncity`
Trashbot Jr., `WitchesCoven` the Witch's Crafting Table, `Xmascrystal` the Snowman). `bazaar17`
("Live and let dye") has badge names but no descriptions, on Habbo too; it is given to the Dye
Bucket, whose custom params are `bazaar17`. That is an inference from the name, which Habbo's older
`ACH_Bazaar` texts bear out ("For dyeing %limit% Summer Bazaar furni using a crafting table.").

If the progress cannot be recorded, the craft still stands and the failure is logged.

## Not built

- **Discovered secret recipes are not remembered.** Whether Habbo lists a secret recipe for a
  player once they have found it has not been checked on Habbo; here it stays secret.
- **A product is one furni.** Every recipe Habbolytics lists makes one.
