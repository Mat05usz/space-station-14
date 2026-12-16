mapping-favourites = Favourites

cmd-mergetouching-desc = Merges every grid that touches a grid edge to edge, and is lined up with it, into one grid.
cmd-mergetouching-help = Usage: mergetouching [grid]
    Without a grid, uses the grid you're over. Each merge keeps the grid with more tiles.
cmd-mergetouching-hint = <grid>
cmd-mergetouching-no-grid = You aren't over a grid. Move over one, or give a grid ID.
cmd-mergetouching-not-grid = {$grid} isn't a grid.
cmd-mergetouching-none = No lined-up grids touch grid {$grid}.
cmd-mergetouching-done = Merged {$count ->
        [one] 1 grid
       *[other] {$count} grids
    } into grid {$grid}.

mapping-select-tooltip = Select and move (7). Drag over an area, release, then left-click where it should go. Middle-click turns it clockwise; right-click cancels.
mapping-copy-tooltip = Copy (8). Drag over an area, release, then left-click wherever a copy should go; keep clicking to place more. Middle-click turns it clockwise; right-click stops.

# The right-click menu's tile and decal entries
mapping-context-tile = {$name} (tile)
mapping-context-decal = {$name} (decal)
mapping-context-pick = Pick
mapping-context-edit = Edit…
mapping-context-delete = Delete

# The right-click menu's edit windows
mapping-decal-edit-title = Edit decal: {$name}
mapping-tile-edit-title = Edit tile: {$name}
mapping-tile-edit-variant = Variant
mapping-tile-edit-rotation = Rotation (clockwise)
mapping-tile-edit-degrees = {$degrees}°
mapping-tile-edit-mirrored = Mirrored
mapping-tile-edit-no-rotation = This tile can't be turned or mirrored.

# The Mark tool: notes for yourself over parts of the map, drawn only in the mapping editor
mapping-mark-tooltip = Mark as boring (9). Drag over an area to mark it. Right-click cuts one tile out of a mark; middle-click removes the whole mark. Marks are only for you: only the mapping editor shows them, and no other tool touches them.
mapping-show-marks-tooltip = Show marks
mapping-mark-boring = BORING

cmd-clearmappingmarks-desc = Removes every mapping editor mark from a grid.
cmd-clearmappingmarks-help = Usage: clearmappingmarks [grid]
    Without a grid, uses the grid you're over.
cmd-clearmappingmarks-hint = <grid>
cmd-clearmappingmarks-no-grid = You aren't over a grid. Move over one, or give a grid ID.
cmd-clearmappingmarks-not-grid = {$grid} isn't a grid.
cmd-clearmappingmarks-done = Removed {$count ->
        [one] 1 mark
       *[other] {$count} marks
    } from grid {$grid}.
