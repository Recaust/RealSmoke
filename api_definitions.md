# RealSmoke API

Everything another mod does with RealSmoke is done in JSON: a patch onto the mod's own blocks, items or entities.
No C# is needed and nothing has to be registered. There are three parts:

| Part | Attach to | Makes |
| --- | --- | --- |
| [`BlockEntityBehaviorRealSmokeEmitter`](#block-emitter) | a block's `entityBehaviors` | smoke from a placed block while it burns |
| [`BlockEntityBehaviorRealGasPump`](#gas-pump) | a block's `entityBehaviors` | a chimney section that moves smoke onward |
| [`realSmokeCarried`](#carried-items) attribute | an item's or block's `attributes` | smoke from an item that is held, worn, dropped or thrown |

The [`realsmokecarried`](#the-realsmokecarried-entity-behavior) entity behavior reads the carried attribute.
RealSmoke attaches it to players, dropped items and projectiles itself. A mod adds it by hand only to its own creatures.

## Shared units

- **Smoke amount** is an integer. Every source ticks once a second, and `smokeProduction` is the amount it
  makes per tick. One smoke parcel holds at most 64.
- **Small emitters** have a `smokeProduction` of 1 or 2. They make one unit per tick, sometimes two while
  their backlog is low, so 1 and 2 behave the same. The server's `SmokeMultiplier` setting does not scale
  them, and its `DisableSmallEmitters` setting turns them off. Above 2, production is multiplied by
  `SmokeMultiplier` and rounded up. The `DisableEquippedEmitters` setting turns off held and worn
  [carried](#carried-items) smoke; items on the ground still smoke.
- **Temperature** is the fire's temperature in °C. It becomes the smoke's starting temperature as
  `max(150, (temperature − 150) / 3)`, so any fire at 600 °C or below gives the coolest smoke, 150.
- **`ByType`**: any property on this page can be given per variant with the game's usual `…ByType` suffix,
  for example `realSmokeCarriedByType: { "*-lit-*": { … } }`. A variant that matches no key gets no smoke.

---

## Block emitter

`BlockEntityBehaviorRealSmokeEmitter` makes a placed block give off smoke while it burns. The block must have a
block entity. Whatever the block entity (or its `BEBehaviorBurning`, if it has one) exposes is what `isSmoking`,
`temperatureFunction` and `extinguishFunction` look up by name.

| Property | Type | Default | Meaning |
| --- | --- | --- | --- |
| `smokeProduction` | int | `0` | Smoke per tick (see [shared units](#shared-units)). |
| `isSmoking` | string | *always smoking* | The name of a `bool` property, field or no-argument method on the block entity. Smoke is made only while it is `true`. `"Filled"` on a torch holder is special-cased to "holds a torch". |
| `temperature` | number | — | A constant fire temperature in °C. |
| `temperatureFunction` | string | — | The name of a `float` or `int` member giving the fire temperature. Used when `temperature` is absent. |
| `ventAbove` | int | `1` | How many blocks above the emitter the smoke is released. |
| `ventAboveCover` | bool | `false` | Ignore `ventAbove` and release the smoke into the first cell above the emitter that it can rise into, up to four blocks, so a buried fire vents above whatever covers it. |
| `emitFrom` | `{x, y, z}` | *none* | Where smoke vented upward starts, in the block's model coordinates (16 is one block); set it above the model so no particle spawns inside it. Without it, smoke starts above the block's collision box, or its selection box when it has no collision box. |
| `emitFromByType` | object | *none* | `emitFrom` per block, keyed by a wildcard pattern matched against the block code's path (without the domain); the first matching pattern in the order written wins, and a plain `emitFrom` applies to the rest. |
| `facingVariant` | string | *none* | The variant group holding the block's horizontal facing. `emitFrom` is written for the block facing north and turned to match. |
| `multiVent` | bool | `false` | Release a share at each of several vents and let smoke back up for longer. For large fires. |
| `canVentSideways` | bool | `true` | If the way up is blocked, try the four sides, and search nearby for a chimney. |
| `canVentFront` | bool | `false` | If the way up is blocked and sideways venting is off, try the block the emitter faces. |
| `extinguishFunction` | string | *none* | What happens when smoke has backed up past its limit: `"CoolNow"` or `"KillFire"`. Omit it and the fire never goes out from backed-up smoke. |

**Invalid values.** If `temperature` and `temperatureFunction` are both absent, or a named member doesn't exist
or has the wrong type, or `extinguishFunction` is not one of the two names, or an `emitFrom` point is missing a coordinate or has one that isn't a finite number, the block fails with an error when
it loads. Nothing falls back silently.

```json
{
  "file": "game:blocktypes/clay/oven.json", "op": "addmerge", "path": "/entityBehaviors",
  "value": [{
    "name": "BlockEntityBehaviorRealSmokeEmitter",
    "properties": {
      "smokeProduction": 3, "isSmoking": "IsBurning", "temperature": 300,
      "ventAbove": 1, "canVentSideways": false, "canVentFront": true
    }
  }]
}
```

---

## Gas pump

`BlockEntityBehaviorRealGasPump` makes a block act as one section of a chimney. It takes smoke from its input
position and moves it to an output position. A chimney is a stack of these, not a single modeled flue.

| Property | Type | Default | Meaning |
| --- | --- | --- | --- |
| `inputLocation` | string | `"below"` | Where smoke is taken from (see locations below). |
| `outputLocations` | string[] | `["above"]` | Where smoke is sent. |
| `outputDistanceFromInput` | int | `1` | How many blocks from the pump the output is. |
| `amountLimit` | int | `64` | The most smoke moved per tick. |
| `isWorking` | string | `"true"` | `"true"`, `"false"`, or the name of a `bool` member on the block entity. The pump moves nothing while it is false. |

Locations are `"below"`, `"above"`, `"within"`, and `"front"`, `"back"`, `"left"` and `"right"`, which are relative to the
block's horizontal facing. An unknown location name means the pump's own position. While the pump is able
to pump (working, with a positive `amountLimit` and an output that is open and not crowded), smoke nearby
treats its input as a way out and flows toward it. An unknown `isWorking`
member fails with an error when the block loads.

```json
{
  "file": "game:blocktypes/clay/chimneycourse.json", "op": "addmerge", "path": "/entityBehaviors",
  "value": [{
    "name": "BlockEntityBehaviorRealGasPump",
    "properties": { "inputLocation": "below", "outputLocations": ["above"], "amountLimit": 64 }
  }]
}
```

---

## Carried items

The `realSmokeCarried` attribute makes an item give off smoke when it is not a placed block. It can smoke while held
in either hand, worn in a gear slot, or lying where it was dropped or thrown. Blocks count as items here:
a torch in the hand is the torch block's item form.

The attribute goes in the collectible's `attributes`. A placed block ignores it; placed blocks use the
[block emitter](#block-emitter).

| Field | Type | Required | Meaning |
| --- | --- | --- | --- |
| `smokeProduction` | int | yes | Smoke per tick (see [shared units](#shared-units)). Must be at least 1. |
| `temperature` | number | yes | Fire temperature in °C. |
| `when` | string[] | yes | The situations the item smokes in (see below). At least one is needed. |
| `emitFrom` | `{x, y, z}` | no, defaults to `{8, 8, 8}` | Where on the item the smoke comes from, in the item's own model coordinates (see below). |
| `element` | string | no | Worn items only. The body shape element the item is attached to, which overrides the parent the wearable's own shape names (see below). |

### `when`: the situations

| Value | The item is… | Engine object |
| --- | --- | --- |
| `"held"` | in either hand of a player or creature | an `EntityAgent`'s hand slot |
| `"worn"` | in a gear slot (clothing, armor, accessories) | the character inventory, or a creature's gear container |
| `"ground"` | lying where it came to rest after being dropped, tossed or thrown | an `EntityItem` on the ground, or any `IProjectile` that has landed (`Stuck`) |

`"ground"` covers both ways an item can end up lying in the world. A torch tossed with the drop key is an
`EntityItem`. An item thrown with a throwing behavior, such as a stone, a spear or a mod's firebomb, is a
projectile entity, and it stays one after it lands until someone picks it up. Both smoke once they are at rest.
Neither smokes while still in the air: moving projectiles are not supported.

An item that changes variant switches its configuration too. When a lit torch goes out in water or burns out it
becomes a different variant, and if the `ByType` pattern doesn't match the new variant, the smoke stops. RealSmoke
never puts carried items out itself.

Smoke starts an eighth of a block above `emitFrom`, clear of the item's model. It leaves with half the carrier's
velocity plus the same upward push a fire's vent gives, so a moving torchbearer's plume trails the torch and rises.
If that point is inside a fully solid block, the smoke stays stored and is tried again on the next tick. A carried
item never goes out, so while its smoke can't be released its store stops growing at one parcel (64).

When one entity carries several smoking items, each makes its own smoke from its own position.
Two torches give two plumes.

### `emitFrom`: where the smoke comes from

`emitFrom` is a point in the **item's model coordinates**, the coordinates its shape file is written in, where 16 is
one block. The default `{8, 8, 8}` is the middle of a one-block model. To find a torch's flame, read the flame
element's position off the torch shape. Values outside 0–16 are allowed for models larger than a block.

The point then goes through the same transforms the game uses to draw the item in each situation. So one
point is right whether the item is in a hand, on a head or on the ground. It also follows whatever shape the
carrier has, so different body types and other creatures need no separate numbers.

| Situation | The point goes through |
| --- | --- |
| held, right hand | the item's `tpHandTransform` → the carrier's `RightHand` attachment point → the carrier's position and facing |
| held, left hand | the item's `tpOffHandTransform` → the `LeftHand` attachment point → position and facing |
| worn | the shape element the wearable is attached to → position and facing |
| ground | the item's `groundTransform` → the item or landed projectile's position and rotation |

**Which element a worn item attaches to.** By default it is the parent element the wearable's own shape names
(`stepParentName`), the one the game draws it on. A creature's attachable slot can rename that parent, for example to fit a
saddle onto a different body. RealSmoke can't see those renames, because the engine keeps the slot configuration
internal. Set `element` for such a slot, for a wearable whose shape doesn't name a parent, or to attach the smoke to a
different body part on purpose.

**When the carrier's pose isn't known.** The server knows where a carrier's hands and head are only if it computes
the carrier's pose. It always does for players. For other creatures it does only if their entity sets
`requirePosesOnServer`. Without a pose, held and worn smoke comes out at the carrier's eye height instead. It still
appears, just less exactly placed.

### Invalid values

A mistake in this attribute never crashes the game and never produces a broken position. Anything invalid
makes the whole attribute count as absent, so the item gives no smoke. The server log gets one warning
at startup, naming the item and the field:

- `smokeProduction` missing, below 1, or not a number;
- `temperature` missing or not a finite number;
- `when` missing, empty, or containing only unknown values (unknown values alongside valid ones are warned about and ignored);
- `emitFrom` present with a coordinate that is missing or not a finite number;
- `element` given on an item whose `when` doesn't include `"worn"` gets a warning, but the rest of the attribute still works.

### Examples

**A held torch, also smoking when dropped.** This is RealSmoke's own torch patch:
```json
{
  "file": "game:blocktypes/wood/torch.json", "op": "addmerge",
  "path": "/attributes/realSmokeCarriedByType",
  "value": {
    "*-lit-*": {
      "smokeProduction": 2, "temperature": 600,
      "emitFrom": { "x": 8, "y": 15, "z": 8 },
      "when": ["held", "ground"]
    }
  }
}
```

**A worn helmet that smokes on the head and after it has been taken off and dropped:**
```json
{
  "file": "mymod:itemtypes/wearable/fierycrown.json", "op": "addmerge",
  "path": "/attributes/realSmokeCarried",
  "value": {
    "smokeProduction": 4, "temperature": 900,
    "emitFrom": { "x": 8, "y": 14, "z": 8 },
    "when": ["worn", "ground"]
  }
}
```

**A thrown item that smokes in the hand and where it lands:**
```json
{
  "file": "mymod:itemtypes/firebomb.json", "op": "addmerge",
  "path": "/attributes/realSmokeCarried",
  "value": {
    "smokeProduction": 8, "temperature": 1100,
    "emitFrom": { "x": 8, "y": 10, "z": 8 },
    "when": ["held", "ground"]
  }
}
```

---

## The `realsmokecarried` entity behavior

This server-side entity behavior makes an entity look through what it carries for items with
[`realSmokeCarried`](#carried-items) and emit smoke for them.

| Entity | How it gets the behavior | What it looks through |
| --- | --- | --- |
| Players | RealSmoke patches `game:entities/humanoid/player` | both hands and the character (gear) inventory |
| Dropped items (`EntityItem`) | RealSmoke adds it when the entity spawns or loads, **only** if its stack has the attribute and its `when` includes `"ground"` | its stack, once it is on the ground |
| Projectiles (any `IProjectile`, from any mod) | RealSmoke adds it when the entity spawns or loads, **only** if its projectile stack has the attribute and its `when` includes `"ground"` | its projectile stack, once it has landed |
| Any other creature | the creature's mod adds it to its entity JSON | both hands, and the inventory of its gear container (`EntityBehaviorContainer`) if it has one |

A mod whose creatures carry torches, or wear something that burns, adds the behavior to the creature's
`server.behaviors`. For exact smoke placement it should also make sure the creature's pose is computed on the
server (see [when the carrier's pose isn't known](#emitfrom-where-the-smoke-comes-from)):
```json
{
  "file": "mymod:entities/torchbearer.json", "op": "addmerge", "path": "/server/behaviors",
  "value": [{ "code": "realsmokecarried" }]
}
```

The behavior takes no properties. Like every RealSmoke source, it gives no smoke while RealSmoke is disabled or
while its chunk isn't fully loaded. Whether a player is nearby makes no difference.

---

## Known limits

Carried smoke is built and unit tested but has not yet been checked in game; held placement, worn placement and
landed projectiles are unverified. The design reasoning is in `.agents/PLAN.md` section 2.12.

Worn smoke is placed on the pose of the element the item hangs from. The wearable's own offset inside its shape is
ignored, because the server never tessellates gear shapes. That is fine for a helmet but off for a long item worn
on the back.

Only the carrier's body yaw is reproduced on the server. Pitch, roll, step pitch, swimming bob and mounts are not,
and neither is a dropped item's random client-side spin, so the plume can sit a fraction of a block off the drawn item.
