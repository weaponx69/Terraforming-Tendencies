# Tab → Starship cutaway (ride-along)

**Date:** 2026-12-07  
**Status:** Approved (Brian)  
**Related:** PK item 28 (ride-along), PK item 30 (Starship cutaway)

## Goal

When the player Tabs onto a colonist who is inside the Starship, open the Enter Ship cutaway and highlight that person’s bay, so they are shown *in the ship* instead of only at the exterior door-cam.

## Behavior

1. **Enter / Tab onto ship-interior colonist**  
   - Open `MainGameStarshipInteriorUI` without ending ride-along.  
   - Keep the spectate nameplate (who + job).  
   - Highlight a bay when mappable (hydro fit/operate, quarters fit, rest bay, crew deck bunks). If unmapped, still open the cutaway.

2. **Who counts as ship-interior**  
   - Indoors (`!DotIsOutdoors`) and on the Command Post / ship job (CP home tile, hydro rack, crew quarters fit).  
   - Habitat Domes, Greenhouse, Science Lab, outdoor EVA: unchanged (no cutaway).

3. **Leave cutaway**  
   - Tab / Shift+Tab to a non-ship person closes the cutaway and restores normal follow / door-cam.  
   - Esc closes the cutaway first (existing `ConsumeEscape` order), then leaves ride-along.  
   - Exiting ride-along, Survey Team armed, or main menu closes the cutaway.  
   - Manual **Enter Ship** from the Command Post menu still ends ride-along (unchanged).

4. **Out of scope today**  
   - 3D camera inside the hull mesh.  
   - Habitat / Greenhouse interior panels.  
   - Walking (F) inside the cutaway.

## Implementation notes

- `MainGameStarshipInteriorUI.Open(keepSpectate:)` / `OpenForSpectate(bayIndex)` so Show does not always call `MainGameSpectate.Exit`.  
- `MainGameColony.TryShipInteriorBayFor(colonist, out bayIndex)` maps job → bay.  
- `MainGameSpectate` syncs cutaway on enter/cycle/exit.
