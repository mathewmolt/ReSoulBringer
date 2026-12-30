# Mel's repeated-purchase freeze

The freeze is in the script resumed after closing the shop, rather than the slot-placement search.
`data/script/southsq.s`, conversation CASE 8 (Seeing), buys via
`ShopPanel MELI_SHOP 100 100 MEL BUYSELL`, then loops while `POS-P-card_facedn`.
Each iteration calls `DeleteObjectsInBackpackWithID P card_facedn 1` and randomly chooses an
unseen card from 16 possibilities. The rebuild registered only the three-word deletion command:
the four-word call did nothing. The same facedown cards stayed in the inventory, all 16 unique-card
flags eventually became set, and the inner `WHILE !gg_FoundCard` could never finish. `StepFrames`
ran that loop without returning to the outer instruction guard or rendering/input.

Original evidence (read-only source):

- `script_handler_world_fx_sound_commands`, **0x5beb90**, dispatches the three-word remove-all
  command to **0x53a208**, and the four-word counted command to
  `inv_person_remove_item_count_by_name`, **0x539b0c**. The latter consumes units across stacks.
- `shop_action_buy_item`, **0x63d104**, charges the per-unit price from **0x63d374**;
  `inv_copy_item_to_player`, **0x6481c0**, copies one unit. The shipped `card_facedn` template
  has value **25**, weight **0**, and MaxStack **1**. `shops.s` stocks 16 separate copies.
  Identical tarot cards therefore occupy separate slots; they must not be made stackable to fix this.
- `inv_try_merge_or_add_item`, **0x542458**, and `inv_find_stackable_match`, **0x5425c8**,
  prefer direct matching slots before descending into subcontainers, and propagate the incoming
  identified bit on merging. Corrected both differences in the rebuild's inventory helper.
  `IsMultiple` is boolean: its template value is not a cap on accumulated stack quantity.
- `objmgr_container_add_item`, **0x67ce10**, searches direct empty slots then subcontainers.
  The rebuild's existing `trad05` refusal keeps stock and gold unchanged when no slot fits.
  This refusal is an existing rebuild improvement: the original buy code pays first and gives
  the item through **0x542898**, which can drop it at the hero's feet when full.

Changes: bind the counted deletion form and consume only its requested units. Zero count is a no-op;
negative counts are ignored rather than reproducing the original's unsigned-quantity corruption.
The uncounted form still deletes all. Add a 10,000-line cooperative budget inside `StepFrames`:
it preserves the frame/IF/WHILE state, logs once, and resumes next tick. This is a responsiveness guard,
not a replacement for correct command dispatch or a change to the original random-card algorithm.

Loop audit: shop stock scans, list rebuild, input hit tests, gold changes and placement scans have finite
bounds. `Inventory.Pad` increases its list toward a fixed bound of at most 25; breadcrumb trimming
reduces its count. Container stack/free-slot/weight/path searches recurse through the item tree;
UI drag/drop already rejects placing a bag inside itself or a descendant. Arbitrarily corrupted
cyclic item graphs supplied directly through public fields are not hardened by this patch.
The actual reachable unbounded loop was waitless script execution. Script recursion via RunS also
consumes this new shared per-run budget. Scripts with genuinely impossible conditions remain busy
but yield to the host instead of freezing it.

Validation:

- Regression replay uses the shipped CASE 8 body unchanged (ShopPanel through MessagesOn), buys 8 cards
  on each of two visits through `ShopScreen.Handle`, resumes the actual script, and checks all 16
  unique flags, consumption, price and restored message state.
- Restoring the old three-word-only binding with the new responsiveness guard retained produces
  **2 failing ShopTests**, including the replay remaining busy after closing the shop. This safely
  reproduces the nontermination without locking the test process.
- Tests also click-buy 60 tarot cards against the 25-slot limit, buy 200 units each of apples/arrows/ham
  into full backpacks with matching stacks, refuse insufficient gold, prefer direct stack slots,
  preserve identification, and search a filled nested inventory before refusing further purchases.
- A waitless-loop test checks that the interpreter yields, then finishes when its condition changes.
