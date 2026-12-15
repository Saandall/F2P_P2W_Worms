namespace F2P_P2W_Worms.Model.Contracts;

// Прямоугольная область мировых пикселей с положительными размерами
public readonly record struct TerrainRect(int X, int Y, int Width, int Height);
