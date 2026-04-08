Generator & Sorter

This exercise implements generation and sorting of very large text files
(100GB+).

---

Generate structured data and sort it using external merge sort with
bounded memory and parallel processing.

---

## Implementation instructions

### Technology stack

- C#
- .NET 6+

---

## How To Run It

### Generator

`generator --size <bytes> [options]`

Example: `generator --size 1073741824 --output data.txt`

---

### Sorter

`sorter --input <file> [options]`

Example: `sorter --input data.txt --output sorted.txt`

---

## Notes

- Generator produces `<number>. <text>` lines
- Sorter uses external merge sort (chunking + k-way merge)
- Designed for large files (100GB+)
- Bounded memory, parallel processing

---

## Tags

`.net` `c#` `cli` `external-merge-sort` `performance` `concurrency`

