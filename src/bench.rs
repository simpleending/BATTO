use batto::{
    fixture::{padded_scene, CASES},
    Decision, Session, Stage,
};
use std::{hint::black_box, time::Instant};

fn quantile(sorted: &[u128], percent: usize) -> u128 {
    sorted[(sorted.len() * percent).div_ceil(100) - 1]
}

pub fn run() -> bool {
    println!(
        "BATTO | {} {} | {} | fixture only | no speech, GUI, I/O or model in timed span",
        std::env::consts::OS,
        std::env::consts::ARCH,
        if cfg!(debug_assertions) {
            "debug"
        } else {
            "optimized"
        }
    );
    let mut passed = true;
    for extra in [0, 160, 1000] {
        let started = Instant::now();
        let scene = padded_scene(extra);
        let init = started.elapsed();
        let count = scene.rows().count();
        let mut session = Session::new(scene);
        let mut correct = 0;
        let mut risky = 0;
        for &(q, expected, ids) in CASES {
            let t = session.begin();
            session.update(&t, 1, Stage::Final, black_box(q)).unwrap();
            let view = session.view();
            let has_ids = view.hits().len() >= ids.len()
                && view.hits().iter().zip(ids).all(|(hit, id)| hit.id == *id);
            if expected == view.decision() && has_ids && (!ids.is_empty() || view.hits().is_empty())
            {
                correct += 1;
            } else {
                eprintln!(
                    "Mismatch {q:?}: expected {expected:?} {ids:?}, got {:?} {:?}",
                    view.decision(),
                    view.hits()
                );
            }
            if expected != Decision::Confirm && view.ticket().is_some() {
                risky += 1;
            }
        }
        if correct != CASES.len() || risky != 0 {
            passed = false;
        }
        let mut samples = Vec::with_capacity(1024);
        for n in 0..1024 {
            let q = CASES[n % CASES.len()].0;
            let turn = session.begin();
            let start = Instant::now();
            session
                .update(&turn, 1, Stage::Partial, black_box(q))
                .unwrap();
            black_box(session.view().decision());
            samples.push(start.elapsed().as_nanos());
            if session.view().ticket().is_some() {
                passed = false;
            }
        }
        samples.sort_unstable();
        println!("{count} permitted rows | scene creation {:.3} ms (one sample) | final decisions+top IDs {correct}/{} | unexpected tickets {risky} | {} warm partial updates: p50 {:.2} us, p95 {:.2} us, p99 {:.2} us",init.as_secs_f64()*1000.,CASES.len(),samples.len(),
                 quantile(&samples,50) as f64/1000., quantile(&samples,95) as f64/1000.,quantile(&samples,99) as f64/1000.);
    }
    println!("Hand-authored regression corpus. Not a model benchmark or end-to-end latency.");
    crate::replay::bench();
    passed
}
