---
summary: Do architectural and performance work at the moment it is noticed rather than deferring it on cost/benefit grounds.
---

# Do structural work now rather than deferring it

Prefer fixing an abstraction, a layering violation or a performance problem at the point it is
noticed over filing it as a follow-up. Do not argue that the cost outweighs the benefit at the
current size of the project; that argument is what causes the problem to be paid for later at a
much higher price.

The cheapest moment to restructure something is the moment the code is already open and the
reason is already understood. A deferred structural fix compounds: every feature built on top of
the wrong shape is another thing that has to be changed when the shape is finally corrected.
