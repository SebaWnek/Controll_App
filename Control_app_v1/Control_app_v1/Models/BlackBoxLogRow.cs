using Avalonia.Media;

namespace Control_app_v1.Models;

public sealed record BlackBoxLogRow(
    string Time,
    string Sequence,
    string Level,
    string Details,
    IBrush Background);
