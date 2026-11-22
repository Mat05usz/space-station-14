using Content.Client.Administration.Managers;
using Content.Client.Gameplay;
using Content.Client.Mapping;
using Content.Shared.Administration;
using Robust.Client.State;
using Robust.Shared.Console;

namespace Content.Client._Starlight.Mapping.Commands;

/// <summary>
/// Toggles the client between the normal game screen and the upstream mapping editor screen
/// (<see cref="MappingState"/>). Upstream unhooked the editor from <c>mappingclientsidesetup</c>
/// shortly after adding it, so nothing else opens it.
/// </summary>
public sealed partial class MappingEditorCommand : LocalizedCommands
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IStateManager _state = default!;

    public override string Command => "mappingeditor";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!_admin.HasFlag(AdminFlags.Mapping))
        {
            shell.WriteError(Loc.GetString("cmd-mappingeditor-no-access"));
            return;
        }

        switch (_state.CurrentState)
        {
            case MappingState:
                _state.RequestStateChange<GameplayState>();
                break;
            case GameplayState:
                _state.RequestStateChange<MappingState>();
                break;
            default:
                shell.WriteError(Loc.GetString("cmd-mappingeditor-not-in-game"));
                break;
        }
    }
}
