using System;

public class StockTicker
{
    public event EventHandler<decimal>? PriceChanged;

    // Called from a background thread while subscribers may unsubscribe on the UI thread.
    public void Publish(decimal price)
    {
        if (PriceChanged != null)
        {
            PriceChanged(this, price);
        }
    }
}
