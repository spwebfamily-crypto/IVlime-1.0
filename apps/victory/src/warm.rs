//! `victory warm`: host pipelines made ahead of a run (`known_pipelines`), in
//! processes of their own: a compiler that crashes or hangs costs one pipeline.

use std::collections::{BTreeMap, HashMap, HashSet};
use std::io::{BufRead, BufReader, Write};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};
use std::time::{Duration, Instant};

use anyhow::{Context, Result};
use victory_hle::known_pipelines as known;

/// Pipelines a process makes before another takes its place: the compiler's
/// and the translations' memory goes with it.
const AT_ONCE: usize = 40;
/// A pipeline that takes longer is taken for one the compiler hangs on.
const LONGEST: Duration = Duration::from_secs(180);

/// As the runs count one that takes long.
const SLOW_MS: f64 = 1000.0;

fn folder() -> Result<PathBuf> {
    let cfg = victory_core::Config::load()?;
    Ok(cfg.cache_subdir("shaders")?.with_file_name("pipelines"))
}

pub fn run(
    jobs: Option<usize>,
    limit: Option<usize>,
    again: bool,
    used: bool,
    these: Option<String>,
) -> Result<()> {
    let dir = folder()?;
    if let Some(these) = these {
        return make(&dir, &these);
    }
    let began = Instant::now();
    victory_hle::known_pipelines::use_translations(dir.with_file_name("shaders"));
    let fingerprint = known::fingerprint();
    std::fs::create_dir_all(&dir)?;
    let results_file = dir.join("warm-results.txt");
    let (keys, offsets): (Vec<_>, Vec<_>) = known::warm_index(&dir).into_iter().unzip();
    let listed = match std::fs::read_to_string(&results_file) {
        Ok(listed) => listed,
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => String::new(),
        Err(error) => return Err(error).context("read warm results"),
    };
    let previous = read_results(&listed, &fingerprint);
    let completed = keys
        .iter()
        .filter(|key| previous.get(key.as_str()) == Some(&"created"))
        .count();
    let recorded = keys
        .iter()
        .filter(|key| previous.contains_key(key.as_str()))
        .count();
    let early = std::fs::read_to_string(dir.join("early-pipelines.txt")).unwrap_or_default();
    let early: HashSet<&str> = early.lines().collect();
    // Those earlier runs drew with first, the others in no order (by key).
    let mut all: Vec<usize> = (0..keys.len())
        .filter(|&n| {
            let key = keys[n].as_str();
            (again || !previous.contains_key(key)) && (!used || early.contains(key))
        })
        .collect();
    all.sort_by_key(|&n| (!early.contains(keys[n].as_str()), &keys[n]));
    all.truncate(limit.unwrap_or(usize::MAX));
    let cores = std::thread::available_parallelism().map_or(4, |n| n.get());
    let jobs = jobs.unwrap_or(cores * 2 / 3).max(1);
    println!(
        "{} pipelines known, {completed} compiled before ({fingerprint}), {} previous failures or exclusions; {} to make, {jobs} processes",
        keys.len(),
        recorded - completed,
        all.len()
    );
    let chunks: Vec<&[usize]> = all.chunks(AT_ONCE).collect();
    let next = AtomicUsize::new(0);
    let mut latest = previous;
    let reports = Mutex::new(Vec::new());
    let open = |path| -> std::io::Result<_> {
        std::fs::OpenOptions::new()
            .create(true)
            .append(true)
            .open(path)
    };
    let output = Mutex::new((open(&results_file)?, open(&dir.join("slow-pipelines.txt"))?));
    std::thread::scope(|s| -> Result<()> {
        let workers: Vec<_> = (0..jobs.min(chunks.len()))
            .map(|_| {
                s.spawn(|| -> Result<()> {
                    while let Some(&chunk) = chunks.get(next.fetch_add(1, Ordering::Relaxed)) {
                        let mut rest = chunk;
                        while !rest.is_empty() {
                            let (mut batch, ended) = child(rest, &offsets)?;
                            let reported = batch.len();
                            rest = &rest[reported..];
                            if let Some(reason) = ended {
                                if let Some((&n, after)) = rest.split_first() {
                                    batch.push((n, 0.0, reason));
                                    rest = after;
                                }
                            }
                            let mut output = lock(&output);
                            let mut journal = String::from("\n");
                            for (n, ms, outcome) in &batch {
                                use std::fmt::Write as _;
                                writeln!(journal, "{fingerprint} {} {outcome}", keys[*n])?;
                                if *ms >= SLOW_MS {
                                    writeln!(output.1, "\n{} {ms:.0}", keys[*n])?;
                                }
                            }
                            output.0.write_all(journal.as_bytes())?;
                            let mut reports = lock(&reports);
                            let before = reports.len();
                            reports.extend(batch);
                            if before / 1000 != reports.len() / 1000 {
                                println!(
                                    "{} of {}, {:.0} s",
                                    reports.len(),
                                    all.len(),
                                    began.elapsed().as_secs_f64()
                                );
                            }
                        }
                    }
                    Ok(())
                })
            })
            .collect();
        for worker in workers {
            worker.join().expect("pipeline worker panicked")?;
        }
        Ok(())
    })?;
    let reports = reports.into_inner().unwrap_or_else(|e| e.into_inner());
    let mut times = Vec::new();
    let mut outcomes = BTreeMap::new();
    let mut totals = BTreeMap::new();
    for (n, ms, outcome) in &reports {
        if *outcome == "created" {
            times.push(*ms);
        }
        *outcomes.entry(*outcome).or_insert(0) += 1;
        latest.insert(keys[*n].as_str(), *outcome);
    }
    for key in &keys {
        *totals
            .entry(latest.get(key.as_str()).copied().unwrap_or("pending"))
            .or_insert(0) += 1;
    }
    times.sort_by(f64::total_cmp);
    let at = |q| {
        times
            .get((times.len() as f64 * q) as usize)
            .copied()
            .unwrap_or(0.0)
    };
    println!(
        "{} compiled in {:.0} s ({} attempted); compile ms: median {:.1}, p90 {:.1}, p99 {:.1}",
        times.len(),
        began.elapsed().as_secs_f64(),
        reports.len(),
        at(0.5),
        at(0.9),
        at(0.99),
    );
    println!("pipeline results this run: {outcomes:?}");
    println!("pipeline book outcomes: {totals:?}");
    Ok(())
}

fn read_results<'a>(listed: &'a str, fingerprint: &str) -> HashMap<&'a str, &'a str> {
    listed
        .lines()
        .filter_map(|line| {
            let mut fields = line.split_whitespace();
            let (version, key, outcome) = (fields.next()?, fields.next()?, fields.next()?);
            (version == fingerprint
                && (pipeline_outcome(outcome).is_some()
                    || matches!(outcome, "timeout" | "worker-exited")))
            .then_some((key, outcome))
        })
        .collect()
}

fn pipeline_outcome(word: &str) -> Option<&'static str> {
    Some(match word {
        "created" => "created",
        "excluded" => "excluded",
        "translation-failed" => "translation-failed",
        "host-refused" => "host-refused",
        "missing-record" => "missing-record",
        _ => return None,
    })
}

fn lock<T>(m: &Mutex<T>) -> std::sync::MutexGuard<'_, T> {
    m.lock().unwrap_or_else(|e| e.into_inner())
}

/// Run a batch in its own process. If it dies after naming a pipeline, skip
/// just that pipeline and return the rest to the next worker process.
fn child(
    these: &[usize],
    offsets: &[u64],
) -> Result<(Vec<(usize, f64, &'static str)>, Option<&'static str>)> {
    use std::os::windows::process::CommandExt;
    const IDLE_PRIORITY_CLASS: u32 = 0x40;
    let list: Vec<String> = these
        .iter()
        .map(|n| format!("{n}:{}", offsets[*n]))
        .collect();
    let mut process = Command::new(std::env::current_exe()?)
        .args(["warm", "--these", &list.join(",")])
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::null())
        .creation_flags(IDLE_PRIORITY_CLASS)
        .spawn()
        .context("start pipeline worker")?;
    let out = process.stdout.take().context("pipeline worker stdout")?;
    let process = Mutex::new(process);
    let (heard, over) = (Mutex::new(Instant::now()), AtomicBool::new(false));
    let hung = AtomicBool::new(false);
    let mut batch = Vec::with_capacity(these.len());
    let mut active = None;
    std::thread::scope(|s| {
        let watchdog = s.spawn(|| {
            while !over.load(Ordering::Acquire) {
                std::thread::park_timeout(Duration::from_millis(500));
                if !over.load(Ordering::Acquire) && lock(&heard).elapsed() > LONGEST {
                    hung.store(true, Ordering::Relaxed);
                    let _ = lock(&process).kill();
                    return;
                }
            }
        });
        for line in BufReader::new(out).lines().map_while(Result::ok) {
            let mut fields = line.split_whitespace();
            let kind = fields.next();
            let Some(n) = fields.next().and_then(|field| field.parse::<usize>().ok()) else {
                continue;
            };
            if these.get(batch.len()) != Some(&n) {
                continue;
            }
            if kind == Some("at") {
                active = Some(n);
                *lock(&heard) = Instant::now();
            } else if kind == Some("result")
                && active == Some(n)
                && let (Some(ms), Some(outcome)) = (
                    fields.next().and_then(|field| field.parse::<f64>().ok()),
                    fields.next().and_then(pipeline_outcome),
                )
            {
                batch.push((n, ms, outcome));
                active = None;
                *lock(&heard) = Instant::now();
            }
        }
        over.store(true, Ordering::Release);
        watchdog.thread().unpark();
    });
    let status = lock(&process).wait().context("wait for pipeline worker")?;
    if batch.len() == these.len() {
        return Ok((batch, None));
    }
    anyhow::ensure!(
        !status.success() && active.is_some(),
        "pipeline worker ended without reporting a result: {status}"
    );
    let reason = if hung.load(Ordering::Relaxed) {
        "timeout"
    } else {
        "worker-exited"
    };
    Ok((batch, Some(reason)))
}

/// What such a process does.
fn make(dir: &Path, these: &str) -> Result<()> {
    let these = these
        .split(',')
        .map(|item| {
            let (index, offset) = item
                .split_once(':')
                .context("--these needs an index and an offset")?;
            Ok((index.parse()?, offset.parse()?))
        })
        .collect::<Result<Vec<_>>>()?;
    let cfg = victory_core::Config::load()?;
    victory_hle::known_pipelines::use_translations(cfg.cache_subdir("shaders")?);
    let mut out = std::io::stdout();
    known::make(dir, &these, |n, came| {
        let told = match came {
            None => writeln!(out, "at {n}"),
            Some((ms, outcome)) => writeln!(out, "result {n} {ms:.2} {outcome}"),
        };
        if told.and_then(|()| out.flush()).is_err() {
            // Whoever asked is gone.
            std::process::exit(1);
        }
    });
    // Without what a run's end does (nothing to save, the host's threads).
    let _ = out.flush();
    std::process::exit(0)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn only_current_terminal_results_are_resumed() {
        let ledger = "old a created\nnew a translation-failed\nnew b created\nnew b timeout\nnew c\nnew d excluded";
        let results = read_results(ledger, "new");
        assert_eq!(
            results,
            HashMap::from([
                ("a", "translation-failed"),
                ("b", "timeout"),
                ("d", "excluded")
            ])
        );
    }
}
