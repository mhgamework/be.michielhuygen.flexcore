namespace FlexGenerators.Sample;

public interface IFlexComponentExample
{
    
}

public class SampleFlexComponent : IFlexComponentExample
{
    public int Value;
    public bool Value2;
}

public class Consumer
{
    public void Test()
    {
        SampleFlexComponent f = new SampleFlexComponent();

        SampleFlexComponentProxy proxy = new SampleFlexComponentProxy(f);

        proxy.Value = 5;
        proxy.Value2 = true;

    }
}