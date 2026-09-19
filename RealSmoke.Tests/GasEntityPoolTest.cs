using RealSmoke;

namespace RealSmoke.Tests;

public class GasEntityPoolTest
{
    private readonly GasEntityPool<EntitySmoke> pool = new GasEntityPool<EntitySmoke>();

    [Fact]
    public void An_empty_pool_hands_back_nothing_rather_than_throwing()
    {
        Assert.Null(pool.TryPop());
        Assert.Equal(0, pool.Count);
    }

    [Fact]
    public void Entities_come_back_out_in_the_order_they_went_in()
    {
        EntitySmoke first = new EntitySmoke();
        EntitySmoke second = new EntitySmoke();

        pool.Add(first);
        pool.Add(second);

        Assert.Same(first, pool.TryPop());
        Assert.Same(second, pool.TryPop());
        Assert.Null(pool.TryPop());
    }

    [Fact]
    public void Adding_the_same_entity_twice_does_not_let_it_be_handed_out_twice()
    {
        EntitySmoke entity = new EntitySmoke();

        pool.Add(entity);
        pool.Add(entity);

        Assert.Equal(1, pool.Count);
        Assert.Same(entity, pool.TryPop());
        Assert.Null(pool.TryPop());
    }

    [Fact]
    public void Removing_an_entity_takes_it_out_of_the_middle_of_the_queue()
    {
        EntitySmoke first = new EntitySmoke();
        EntitySmoke middle = new EntitySmoke();
        EntitySmoke last = new EntitySmoke();
        pool.Add(first);
        pool.Add(middle);
        pool.Add(last);

        Assert.True(pool.Remove(middle));

        Assert.Same(first, pool.TryPop());
        Assert.Same(last, pool.TryPop());
    }

    [Fact]
    public void Removing_an_entity_the_pool_never_held_reports_that_it_was_not_there()
    {
        Assert.False(pool.Remove(new EntitySmoke()));
    }

    [Fact]
    public void An_entity_that_was_popped_can_be_returned_to_the_pool_again()
    {
        EntitySmoke entity = new EntitySmoke();
        pool.Add(entity);
        pool.TryPop();

        pool.Add(entity);

        Assert.Equal(1, pool.Count);
    }
}
