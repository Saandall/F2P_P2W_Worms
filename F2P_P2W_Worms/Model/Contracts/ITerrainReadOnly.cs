namespace F2P_P2W_Worms.Model.Contracts;

// Предоставляет размеры и чтение физической маски в мировых пикселях
public interface ITerrainReadOnly
{
    int Width { get; }
    int Height { get; }
    bool IsSolid(int x, int y);
}
