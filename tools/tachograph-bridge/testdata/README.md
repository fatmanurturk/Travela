# Anonymous binary regression fixture

`anonymized-g1.ddd` contains the Generation 1 EF blocks, rewrapped in their
five-byte TLV headers, from Way Platform's already anonymized
`internal/card/testdata/records/000-anonymized/*.hexdump`.

Source: https://github.com/way-platform/tachograph-go/tree/95ca68093ad6e7d25deb7c0de0c45a3c9abcedab/internal/card/testdata/records/000-anonymized

License: MIT, reproduced in `../THIRD_PARTY_LICENSE.txt`. The upstream
anonymizer changes record lengths and wraps timestamps. **This fixture is a
rejection regression test**, not proof of successful real-card acceptance.

`spec-g1.ddd` is explicitly synthetic binary test data: anonymized ICC, IC and
identity fields from the same source, a correctly sized G1 application header,
and 30 generated daily records with known minute bitfields. It verifies TLV,
cyclic records, midnight, and process/API integration. It is not an original
hardware download and must never be presented as one.

The real-card test requires `TRAVELA_REAL_DRIVER_DDD` pointing to an authorized
original file outside the repository. When absent it is reported as skipped.
Tests print no personal card data. No original personal card files are committed.
