# Economy Design

## Sources (coins created)
Monster coin drops, pickpocketing, quest rewards, starting coins, and selling to NPC shops. The general store buys tradeable goods at 40% of value, scaled down as stock grows, and there is **no one-coin floor**: once an item would fetch less than a coin the shop refuses it. Every item has a use (a test enforces it), so cheap goods such as arrow shafts and feathers are meant to be traded to the players who level with them, not turned into new coins. Burnt food is worthless junk.

## Sinks (coins destroyed)
Shop purchases (tools, runes, feathers, bowstrings, cosmetics, bread), tannery fees, the 2% Tradehall seller tax, coins lost on death, **waystone fees** (25 + 0.6 per metre; wealthy, efficient adventurers use them most) and **pickpocket fines** (12% of failed thefts, 3 + level/3 coins).

## Item sinks
Food eaten, runes cast, arrows fired, crafting inputs, quest deliveries, items dropped from the pack, items lost on death, and shop stock shipped out over time.

## The Tradehall
An order book per item with escrow on placement (coins or items), price-time matching at the resting order's price, refunds of overbids, a 2% tax, 8 slots per adventurer (AI frees its stalest slot), 2-day expiry for AI orders, and a guide price that is a volume-weighted moving average of trades. Daily price/volume history feeds charts. Spikes and crashes are detected and reported in news and in chat, explained by who actually bought or sold.

## Behaviour
- **Sellers** list surplus (never their best tools, quest items or best gear), keep a working stock for skills they like, undercut more when impatient, and never go below the store floor if they are knowledgeable.
- **Buyers** bid near the cheapest asks, with willingness shaped by patience, knowledge and spending; they raise a bid up to 3 times, then fall back to other sources.
- **Merchants** relist holdings above guide price, snap up asks below guide (liquid items only), and keep standing bids.
- **Ironmen** cannot use the Tradehall or direct trades.

## Measured (500 adventurers, days 8–14)
About 969k coins created and 545k destroyed; 124k items worth 1.22M coins traded; the richest 10% hold 54% of wealth. Raw materials still trade below base value, so balancing continues.
