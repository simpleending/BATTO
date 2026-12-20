use batto::{
    demo_scene,
    ingress::{Frame, HudState, Ingress, FRAME_MS, SILENCE_TICKS},
};
use std::{hint::black_box, time::Instant};

fn print_hud(s: &Ingress, at: usize) {
    let h = s.hud();
    println!("{at:04} ms (virtual) {:?}, source={}, mic={}, level={}, top={}, can_confirm={}, selected={}",
        h.state,h.source,h.mic_active,h.level,h.candidates.first().map_or("-",|h|h.label.as_str()),h.can_confirm,
        h.selected.map_or("-",|h|h.label.as_str()));
}

/// Virtual timings describe controlled inputs. The actual CPU-span samples are reported separately.
pub fn demo() {
    let mut s = Ingress::new(demo_scene());
    println!(
        "Generated PCM level meter + scripted transcript. No recognition, microphone or playback."
    );
    print_hud(&s, 0);
    let t = s.start();
    for i in 1..=4 {
        s.frame(&t, Frame::tone(25 + 10 * i)).unwrap();
        if i == 2 {
            print_hud(&s, 2 * FRAME_MS);
        }
    }
    s.partial(&t, 1, "open set").unwrap();
    print_hud(&s, 4 * FRAME_MS);
    s.frame(&t, Frame::tone(52)).unwrap();
    s.partial(&t, 2, "open settings actually profile").unwrap();
    print_hud(&s, 5 * FRAME_MS);
    for _ in 0..SILENCE_TICKS {
        s.frame(&t, Frame::silence()).unwrap();
    }
    let end = (5 + SILENCE_TICKS) * FRAME_MS;
    print_hud(&s, end);
    s.wait_tick(&t).unwrap();
    s.final_text(&t, 3, "open settings actually profile")
        .unwrap();
    print_hud(&s, end + FRAME_MS);
    assert_eq!(s.hud().state, HudState::Preview);
    assert!(s.hud().can_confirm && s.hud().selected.is_none());
    println!("Fixture user explicitly confirms the current preview.");
    s.confirm(s.hud().epoch).unwrap();
    print_hud(&s, end + 2 * FRAME_MS);
    assert_eq!(s.hud().selected.unwrap().label, "Profile");
}

fn p95(mut input: Vec<u128>) -> f64 {
    input.sort_unstable();
    input[(input.len() * 95).div_ceil(100) - 1] as f64 / 1000.
}

pub fn bench() {
    let mut s = Ingress::new(demo_scene());
    let mut meter = Vec::with_capacity(1024);
    let mut partial = Vec::with_capacity(1024);
    let mut final_route = Vec::with_capacity(1024);
    let mut confirm = Vec::with_capacity(1024);
    for n in 0..1024 {
        let t = s.start();
        let pcm = black_box(Frame::tone(16 + (n % 80) as u8));
        let start = Instant::now();
        s.frame(&t, pcm).unwrap();
        black_box(s.hud().level);
        meter.push(start.elapsed().as_nanos());
        s.frame(&t, Frame::tone(36)).unwrap();
        let start = Instant::now();
        s.partial(&t, 1, black_box("open set")).unwrap();
        black_box(s.hud().state);
        partial.push(start.elapsed().as_nanos());
        s.release(&t).unwrap();
        let start = Instant::now();
        let (q, wanted) = if n % 2 == 0 {
            ("open settings actually profile", "Profile")
        } else {
            ("open settings", "Settings")
        };
        s.final_text(&t, 2, black_box(q)).unwrap();
        let h = s.hud();
        final_route.push(start.elapsed().as_nanos());
        assert!(h.can_confirm);
        let current = h.epoch;
        let start = Instant::now();
        s.confirm(current).unwrap();
        let selected = s.hud().selected.unwrap();
        confirm.push(start.elapsed().as_nanos());
        assert_eq!(selected.label, wanted);
    }
    println!("Generated-frame path | 1024 cycles | p95: meter {:.2} us, scripted partial {:.2} us, final route {:.2} us, explicit fixture commit {:.2} us",p95(meter),p95(partial),p95(final_route),p95(confirm));
    println!("Separate CPU spans only. Excludes audio capture, waiting, speech recognition, inference and rendering.");
}
