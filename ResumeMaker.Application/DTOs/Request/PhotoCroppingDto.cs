namespace ResumeMaker.Application.DTOs.Request;

public sealed record PhotoCroppingDto
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public double Zoom { get; init; } = 1.0;
}