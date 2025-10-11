namespace RealSmoke.Interfaces;

public interface IDeactivatable
{
    public bool Deactivated { get; }

    public void Activate();

    public void Deactivate();
}
