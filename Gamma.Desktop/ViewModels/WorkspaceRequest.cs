using Gamma.Core.Theory;

namespace Gamma.Desktop.ViewModels;

public sealed record WorkspaceRequest(
    RootEntity Root,
    string ScaleId,
    string PositionId,
    RunDirection Direction,
    bool Degrees);
