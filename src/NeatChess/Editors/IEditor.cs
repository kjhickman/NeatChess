/// <summary>A model a form follows: it raises <see cref="Changed"/> after anything a form shows of it changed.</summary>
interface IEditor
{
    event Action? Changed;
}
