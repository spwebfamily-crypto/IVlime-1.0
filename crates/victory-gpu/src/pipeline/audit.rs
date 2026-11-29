//! Runtime coverage events for draw and dispatch pipelines.
use std::collections::HashSet;
use std::sync::{Mutex, OnceLock};

pub(crate) fn on() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| crate::switch::on("VICTORY_PIPELINE_AUDIT"))
}

pub(super) fn request(key: &str, shaders: &str) {
    tracing::info!(target: "victory_gpu::pipeline_audit", "pipeline-audit requested {key} {shaders}");
}

pub(super) fn failure(key: &str, reason: &str) {
    tracing::info!(target: "victory_gpu::pipeline_audit", "pipeline-audit failed {key} {reason}");
}

/// A command that uses this PSO was recorded on a list whose fence completed.
pub(crate) fn completed<'a>(keys: impl IntoIterator<Item = &'a String>) {
    static SEEN: Mutex<Option<HashSet<String>>> = Mutex::new(None);
    let mut seen = SEEN.lock().unwrap_or_else(|e| e.into_inner());
    let seen = seen.get_or_insert_with(HashSet::new);
    for key in keys {
        if !seen.contains(key) {
            seen.insert(key.clone());
            tracing::info!(target: "victory_gpu::pipeline_audit", "pipeline-audit completed {key}");
        }
    }
}
