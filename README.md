# Personal-Finance-Planner
## Live stock prices (optional)

The Investments page can value your holdings with live prices from [Finnhub](https://finnhub.io)
(free plan: US stocks and ETFs, 60 lookups per minute). Without a key everything still works and
you type prices yourself.

1. Create a free account at https://finnhub.io/register and copy your API key.
2. Store it with .NET user-secrets (kept outside the repo, so it is never committed):

   ```
   cd FinanceApp
   dotnet user-secrets set "MarketData:FinnhubApiKey" "YOUR_KEY"
   ```

   Or set the environment variable `MarketData__FinnhubApiKey`.
3. Apply the new database migration: `dotnet ef database update` (inside `FinanceApp/`).
