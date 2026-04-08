# Generator

CLI tool for generating very large text files (100GB+) with controlled structure and duplication.

---

## Usage

`generator --size <bytes> [options]`

Example:

`generator --size 1073741824 --output data.txt --dup-rate 0.3`

### Options

| Option        | Description                         | Default        |
|---------------|-------------------------------------|----------------|
| `--size`      | Target file size (bytes)            | **required**   |
| `--output`    | Output file path                    | `output.txt`   |
| `--dup-pool`  | Duplication pool size               | `1000`         |
| `--dup-rate`  | Duplication probability (0–1)       | `0.2`          |
| `--min-int`   | Minimum integer                     | `0`            |
| `--max-int`   | Maximum integer                     | `int.MaxValue` |
| `--min-str`   | Minimum string length               | `1`            |
| `--max-str`   | Maximum string length               | `128`          |
| `--async`     | Enable async generation             | `false`        |

### Exit Codes

- `0` — success  
- `1` — runtime error  
- `2` — invalid arguments

---

## Output File Format

Each line: `<number>. <text>\n`

- nubmer: integer, `[MinNumber, MaxNumber]`  
- text: string, random lowercase ASCII (`a-z`), first letter uppercase, UTF-8 encoded

---

## Performance

- Constant memory usage (~1MB + pool)
- Near disk throughput
- Exact file size (last line may be truncated)
- Expected throughput, disk-bound

| Storage  | Speed        | 100GB time    |
| -------- | ------------ | ------------- |
| HDD      | 100–200 MB/s | 8–15 minutes  |
| SATA SSD | 400–550 MB/s | 3–5 minutes   |
| NVMe SSD | 1–3 GB/s     | 30–90 seconds |

---  

## Notes

- Duplication reuses previously generated **text** (not full lines)
- Parallel mode splits work into independent chunks (no shared state)  