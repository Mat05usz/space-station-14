using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map.Components;

namespace Content.Server._Starlight.Mapping.Commands;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class MergeTouchingGridsCommand : LocalizedEntityCommands
{
    [Dependency] private MappingGridMergeSystem _merge = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    public override string Command => "mergetouching";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        EntityUid grid;
        switch (args.Length)
        {
            case 0:
                if (shell.Player?.AttachedEntity is not { } player ||
                    !_maps.TryFindGridAt(_xform.GetMapCoordinates(player), out grid, out _))
                {
                    shell.WriteError(Loc.GetString("cmd-mergetouching-no-grid"));
                    return;
                }
                break;
            case 1:
                if (!NetEntity.TryParse(args[0], out var netGrid) ||
                    !EntityManager.TryGetEntity(netGrid, out var target) ||
                    !EntityManager.HasComponent<MapGridComponent>(target))
                {
                    shell.WriteError(Loc.GetString("cmd-mergetouching-not-grid", ("grid", args[0])));
                    return;
                }
                grid = target.Value;
                break;
            default:
                shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
                return;
        }

        var (result, merged) = _merge.MergeTouching(grid);
        shell.WriteLine(merged == 0
            ? Loc.GetString("cmd-mergetouching-none", ("grid", EntityManager.GetNetEntity(grid)))
            : Loc.GetString("cmd-mergetouching-done", ("count", merged), ("grid", EntityManager.GetNetEntity(result))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.Components<MapGridComponent>(args[0], EntityManager),
                Loc.GetString("cmd-mergetouching-hint"))
            : CompletionResult.Empty;
    }
}
