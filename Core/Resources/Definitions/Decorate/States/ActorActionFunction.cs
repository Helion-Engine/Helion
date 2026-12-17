namespace Helion.Resources.Definitions.Decorate.States;

public class ActorActionFunction(string functionName, object[] args)
{
    public readonly string FunctionName = functionName;
    public readonly object[] Args = args;

    public override string ToString() => FunctionName;
}
