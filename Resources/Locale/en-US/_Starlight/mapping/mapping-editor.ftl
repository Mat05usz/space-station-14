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
