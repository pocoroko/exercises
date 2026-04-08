Sorter

CLI tool for sorting very large text files (100GB+) using external merge
sort with bounded memory and parallel processing.

---

## Usage

`sorter --input <file> [options]`

Example:

`sorter --input data.txt --output sorted.txt --chunk-size 2000000`

---

## Options

---

Option Description Default

---

`--input` Input file path **required**

`--output` Output file path `output-sorted.txt`

`--chunk-size` Number of lines per chunk `2,000,000`

---

## Exit Codes

- `0` --- success\
- `1` --- runtime error\
- `2` --- invalid arguments\
- `130` --- cancelled (SIGINT)

---

## Input Format

Each line:

`<number>. <text>\n`

Constraints: - `number`: integer (`int`) - `text`: non-empty string
(≤128 chars) - UTF-8 encoding

---

## Sorting Criteria

1. Sort by `text` (ordinal, ascending)\
2. If equal → sort by `number` (ascending)

---

## Architecture

### Phase 1 --- Chunking

- Read input file sequentially
- Split into chunks (`chunk-size`)
- Parse and sort each chunk in memory
- Write sorted chunks to temporary files

### Phase 2 --- Merge

- K-way merge using priority queue
- Sequential read from chunk files
- Stream output to final file

---

## Implementation Details

- External merge sort (disk-backed)
- Bounded memory usage
- Parallel chunk processing (Channels + workers)
- Sequential IO (optimized for throughput)
- Binary intermediate format (optional optimization)
- Byte-level comparison in merge (hardcore mode)

---

## Performance

- Memory usage: O(chunk size)
- CPU-bound during chunking
- IO-bound during merge (after optimizations)

### Throughput
 
 Text (baseline) 50--80 MB/s
 Binary chunks 60--100 MB/s
 Byte-level merge 60--120 MB/s

##Notes

- Temporary files are created in OS temp directory
- Temp directory is deleted after completion
- Empty lines are ignored
- Invalid lines cause failure with context
- Output uses UTF-8 without BOM and `\n` line endings