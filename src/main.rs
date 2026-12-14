#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]
#![cfg_attr(not(windows), allow(dead_code))]

#[cfg(windows)]
mod app {
    use eframe::egui::{self, Color32, RichText, Stroke, Vec2};
    use std::collections::{HashMap, HashSet};
    use std::ffi::{c_void, OsString};
    use std::mem;
    use std::os::windows::ffi::OsStringExt;

    const GWL_EXSTYLE: i32 = -20;
    const WS_EX_LAYERED: isize = 0x0008_0000;
    const LWA_ALPHA: u32 = 0x2;
    const WCA_ACCENT_POLICY: i32 = 19;
    const ACCENT_DISABLED: i32 = 0;
    const ACCENT_ENABLE_ACRYLIC_BLUR_BEHIND: i32 = 4;
    const GLASS_TINT: u32 = 0xCC2B2016;
    const PROCESS_QUERY_LIMITED_INFORMATION: u32 = 0x1000;

    type Hwnd = *mut c_void;

    #[repr(C)]
    struct AccentPolicy {
        state: i32,
        flags: i32,
        gradient_color: u32,
        animation_id: i32,
    }

    #[repr(C)]
    struct WindowCompositionAttributeData {
        attribute: i32,
        data: *mut c_void,
        size_of_data: usize,
    }

    type SetWindowCompositionAttributeFn =
        unsafe extern "system" fn(Hwnd, *mut WindowCompositionAttributeData) -> i32;
    type FarProc = unsafe extern "system" fn() -> isize;

    #[link(name = "user32")]
    unsafe extern "system" {
        fn EnumWindows(
            callback: Option<unsafe extern "system" fn(Hwnd, isize) -> i32>,
            data: isize,
        ) -> i32;
        fn IsWindowVisible(hwnd: Hwnd) -> i32;
        fn IsWindow(hwnd: Hwnd) -> i32;
        fn GetWindowTextLengthW(hwnd: Hwnd) -> i32;
        fn GetWindowTextW(hwnd: Hwnd, text: *mut u16, max_count: i32) -> i32;
        fn GetWindowThreadProcessId(hwnd: Hwnd, process_id: *mut u32) -> u32;
        fn GetWindowLongPtrW(hwnd: Hwnd, index: i32) -> isize;
        fn SetWindowLongPtrW(hwnd: Hwnd, index: i32, value: isize) -> isize;
        fn SetLayeredWindowAttributes(hwnd: Hwnd, color_key: u32, alpha: u8, flags: u32) -> i32;
        fn GetLayeredWindowAttributes(
            hwnd: Hwnd,
            color_key: *mut u32,
            alpha: *mut u8,
            flags: *mut u32,
        ) -> i32;
    }

    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn GetCurrentProcessId() -> u32;
        fn OpenProcess(access: u32, inherit_handle: i32, process_id: u32) -> Hwnd;
        fn QueryFullProcessImageNameW(
            process: Hwnd,
            flags: u32,
            image_name: *mut u16,
            size: *mut u32,
        ) -> i32;
        fn GetModuleHandleW(module_name: *const u16) -> Hwnd;
        fn GetProcAddress(module: Hwnd, name: *const u8) -> Option<FarProc>;
        fn CloseHandle(handle: Hwnd) -> i32;
        fn SetLastError(error: u32);
        fn GetLastError() -> u32;
    }

    #[derive(Clone)]
    struct WindowInfo {
        handle: isize,
        title: String,
        process: String,
    }

    #[derive(Clone, Copy)]
    struct OriginalState {
        extended_style: isize,
        was_layered: bool,
        color_key: u32,
        alpha: u8,
        flags: u32,
    }

    #[derive(Default)]
    struct WindowController {
        original: HashMap<isize, OriginalState>,
        applied_alpha: HashMap<isize, u8>,
        glass_applied: HashSet<isize>,
    }

    impl WindowController {
        fn opacity(&self, handle: isize) -> Option<u8> {
            if let Some(alpha) = self.applied_alpha.get(&handle) {
                return Some(*alpha);
            }
            unsafe {
                if GetWindowLongPtrW(hwnd(handle), GWL_EXSTYLE) & WS_EX_LAYERED == 0 {
                    return Some(255);
                }
                let mut color_key = 0;
                let mut alpha = 255;
                let mut flags = 0;
                if GetLayeredWindowAttributes(hwnd(handle), &mut color_key, &mut alpha, &mut flags)
                    == 0
                {
                    return None;
                }
                Some(if flags & LWA_ALPHA != 0 { alpha } else { 255 })
            }
        }

        fn apply(&mut self, handle: isize, percent: u8) -> Result<bool, String> {
            unsafe {
                if IsWindow(hwnd(handle)) == 0 {
                    return Err("La fenêtre n’existe plus.".into());
                }

                if let std::collections::hash_map::Entry::Vacant(entry) =
                    self.original.entry(handle)
                {
                    let extended_style = GetWindowLongPtrW(hwnd(handle), GWL_EXSTYLE);
                    let was_layered = extended_style & WS_EX_LAYERED != 0;
                    let mut state = OriginalState {
                        extended_style,
                        was_layered,
                        color_key: 0,
                        alpha: 255,
                        flags: 0,
                    };
                    if was_layered
                        && GetLayeredWindowAttributes(
                            hwnd(handle),
                            &mut state.color_key,
                            &mut state.alpha,
                            &mut state.flags,
                        ) == 0
                    {
                        return Err(
                            "Cette fenêtre gère sa transparence et ne peut pas être modifiée sans risque."
                                .into(),
                        );
                    }
                    entry.insert(state);
                }

                let current_style = GetWindowLongPtrW(hwnd(handle), GWL_EXSTYLE);
                if current_style & WS_EX_LAYERED == 0
                    && !set_window_long(hwnd(handle), GWL_EXSTYLE, current_style | WS_EX_LAYERED)
                {
                    return Err(last_error("Impossible de modifier le style de la fenêtre."));
                }

                let alpha = ((percent as f32 * 255.0 / 100.0).round() as i32).clamp(0, 255) as u8;
                if SetLayeredWindowAttributes(hwnd(handle), 0, alpha, LWA_ALPHA) == 0 {
                    let message = last_error("Impossible d’appliquer l’opacité.");
                    if !self.original[&handle].was_layered {
                        let _ = set_window_long(
                            hwnd(handle),
                            GWL_EXSTYLE,
                            self.original[&handle].extended_style,
                        );
                    }
                    return Err(message);
                }
                self.applied_alpha.insert(handle, alpha);
                Ok(set_glass_effect(hwnd(handle), true))
            }
        }

        fn restore(&mut self, handles: &[isize]) -> Vec<String> {
            let mut errors = Vec::new();
            for handle in handles {
                let Some(state) = self.original.get(handle).copied() else {
                    continue;
                };
                unsafe {
                    if IsWindow(hwnd(*handle)) == 0 {
                        self.forget(*handle);
                        continue;
                    }
                    let glass_restored = !self.glass_applied.contains(handle)
                        || set_glass_effect(hwnd(*handle), false);
                    if glass_restored {
                        self.glass_applied.remove(handle);
                    }
                    let opacity_restored = if state.was_layered {
                        SetLayeredWindowAttributes(
                            hwnd(*handle),
                            state.color_key,
                            state.alpha,
                            state.flags,
                        ) != 0
                    } else {
                        set_window_long(hwnd(*handle), GWL_EXSTYLE, state.extended_style)
                    };
                    if opacity_restored && glass_restored {
                        self.forget(*handle);
                    } else {
                        if !opacity_restored {
                            errors.push(format!(
                                "{} : {}",
                                window_title(*handle),
                                last_error("Impossible de restaurer l’opacité.")
                            ));
                        }
                        if !glass_restored {
                            errors.push(format!(
                                "{} : impossible de désactiver le filtre de verre dépoli.",
                                window_title(*handle)
                            ));
                        }
                    }
                }
            }
            errors
        }

        fn forget(&mut self, handle: isize) {
            self.original.remove(&handle);
            self.applied_alpha.remove(&handle);
            self.glass_applied.remove(&handle);
        }
    }

    impl Drop for WindowController {
        fn drop(&mut self) {
            let handles: Vec<_> = self.original.keys().copied().collect();
            let errors = self.restore(&handles);
            for error in errors {
                eprintln!("{error}");
            }
        }
    }

    struct NexusApp {
        controller: WindowController,
        windows: Vec<WindowInfo>,
        drafts: HashMap<isize, u8>,
        search: String,
        status: String,
        close_restored: bool,
    }

    impl NexusApp {
        fn new() -> Self {
            let windows = enumerate_windows();
            Self {
                controller: WindowController::default(),
                windows,
                drafts: HashMap::new(),
                search: String::new(),
                status: "SYSTÈME PRÊT".into(),
                close_restored: false,
            }
        }

        fn refresh(&mut self) {
            self.windows = enumerate_windows();
            let alive: HashSet<_> = self.windows.iter().map(|window| window.handle).collect();
            self.drafts.retain(|handle, _| alive.contains(handle));
            self.status = format!(
                "SYSTÈME PRÊT  •  {} fenêtre(s) visible(s) détectée(s)",
                self.windows.len()
            );
        }

        fn restore_all(&mut self) -> Vec<String> {
            let handles: Vec<_> = self.controller.original.keys().copied().collect();
            let errors = self.controller.restore(&handles);
            self.refresh();
            if errors.is_empty() {
                self.status = format!("ÉTAT INITIAL RESTAURÉ  •  {} fenêtre(s)", handles.len());
            } else {
                self.status = errors.join("  •  ");
            }
            errors
        }

        fn apply_window(&mut self, handle: isize, percent: u8) {
            match self.controller.apply(handle, percent) {
                Ok(true) => {
                    self.status = format!("VERRE DÉPOLI APPLIQUÉ  •  {percent}%");
                    self.controller.glass_applied.insert(handle);
                }
                Ok(false) => {
                    self.status = format!(
                        "OPACITÉ APPLIQUÉE  •  {percent}%  •  Filtre indisponible sur cette fenêtre"
                    );
                }
                Err(error) => self.status = format!("ÉCHEC  •  {error}"),
            }
        }
    }

    impl eframe::App for NexusApp {
        fn update(&mut self, ctx: &egui::Context, _frame: &mut eframe::Frame) {
            let close_requested = ctx.input(|input| input.viewport().close_requested());
            if close_requested && !self.close_restored {
                let errors = self.restore_all();
                if errors.is_empty() {
                    self.close_restored = true;
                } else {
                    ctx.send_viewport_cmd(egui::ViewportCommand::CancelClose);
                }
            }

            let cyan = Color32::from_rgb(72, 230, 246);
            let pale = Color32::from_rgb(242, 248, 255);
            let muted = Color32::from_rgb(150, 174, 196);
            let bg = Color32::from_rgb(8, 13, 27);
            let card = Color32::from_rgb(17, 30, 48);

            egui::CentralPanel::default()
                .frame(egui::Frame::new().fill(bg).inner_margin(18.0))
                .show(ctx, |ui| {
                    egui::Frame::new()
                        .fill(Color32::from_rgb(21, 34, 64))
                        .stroke(Stroke::new(1.0_f32, cyan.gamma_multiply(0.55)))
                        .corner_radius(egui::CornerRadius::same(12))
                        .inner_margin(18.0)
                        .show(ui, |ui| {
                            ui.horizontal(|ui| {
                                ui.heading(RichText::new("NEXUS").size(30.0).strong().color(pale));
                                ui.with_layout(
                                    egui::Layout::right_to_left(egui::Align::Center),
                                    |ui| {
                                        ui.label(
                                            RichText::new("SYSTEM ONLINE  //  WINDOWS CONTROL")
                                                .monospace()
                                                .size(11.0)
                                                .color(muted),
                                        );
                                    },
                                );
                            });
                            ui.label(
                                RichText::new("CONTRÔLE DE TRANSPARENCE DES FENÊTRES")
                                    .strong()
                                    .color(cyan),
                            );
                        });

                    ui.add_space(12.0);
                    ui.horizontal(|ui| {
                        ui.label(RichText::new("FENÊTRES DÉTECTÉES").strong().color(cyan));
                        ui.label(
                            RichText::new(format!("// {:02}", self.windows.len()))
                                .monospace()
                                .color(muted),
                        );
                        ui.add_space(8.0);
                        ui.add(
                            egui::TextEdit::singleline(&mut self.search)
                                .hint_text("Rechercher une fenêtre...")
                                .desired_width(220.0),
                        );
                        if ui.button("ACTUALISER").clicked() {
                            self.refresh();
                        }
                        let restore = ui.add_enabled(
                            !self.controller.original.is_empty(),
                            egui::Button::new("TOUT RESTAURER"),
                        );
                        if restore.clicked() {
                            self.restore_all();
                        }
                    });
                    ui.add_space(8.0);
                    ui.separator();

                    egui::ScrollArea::vertical()
                        .auto_shrink([false, false])
                        .show(ui, |ui| {
                            let query = self.search.to_lowercase();
                            let windows: Vec<_> = self
                                .windows
                                .iter()
                                .filter(|window| {
                                    query.is_empty()
                                        || window.title.to_lowercase().contains(&query)
                                        || window.process.to_lowercase().contains(&query)
                                })
                                .cloned()
                                .collect();
                            for window in windows {
                                let handle = window.handle;
                                let current = self.controller.opacity(handle);
                                let percent = current
                                    .map(|alpha| (alpha as f32 * 100.0 / 255.0).round() as u8)
                                    .unwrap_or(100);
                                let mut value = *self.drafts.entry(handle).or_insert(percent);
                                let mut apply_clicked = false;
                                let mut restore_clicked = false;

                                egui::Frame::new()
                                    .fill(card)
                                    .stroke(Stroke::new(
                                        1.0_f32,
                                        Color32::from_rgb(62, 103, 133),
                                    ))
                                    .corner_radius(egui::CornerRadius::same(10))
                                    .inner_margin(12.0)
                                    .show(ui, |ui| {
                                        ui.horizontal(|ui| {
                                            ui.label(
                                                RichText::new(&window.title)
                                                    .strong()
                                                    .size(15.0)
                                                    .color(pale),
                                            );
                                            ui.with_layout(
                                                egui::Layout::right_to_left(egui::Align::Center),
                                                |ui| {
                                                    ui.label(
                                                        RichText::new(
                                                            window.process.to_uppercase(),
                                                        )
                                                        .monospace()
                                                        .size(11.0)
                                                        .color(muted),
                                                    );
                                                },
                                            );
                                        });
                                        ui.add_space(6.0);
                                        ui.horizontal(|ui| {
                                            ui.add_enabled_ui(current.is_some(), |ui| {
                                                ui.add(
                                                    egui::Slider::new(&mut value, 10..=100)
                                                        .suffix("%")
                                                        .show_value(false),
                                                );
                                            });
                                            ui.label(
                                                RichText::new(format!("{value}%"))
                                                    .monospace()
                                                    .strong()
                                                    .color(cyan),
                                            );
                                            apply_clicked = ui
                                                .add_enabled(
                                                    current.is_some(),
                                                    egui::Button::new("APPLIQUER"),
                                                )
                                                .clicked();
                                            restore_clicked = ui
                                                .add_enabled(
                                                    self.controller.original.contains_key(&handle),
                                                    egui::Button::new("RESTAURER"),
                                                )
                                                .clicked();
                                        });
                                    });
                                self.drafts.insert(handle, value);
                                if apply_clicked {
                                    self.apply_window(handle, value);
                                }
                                if restore_clicked {
                                    let errors = self.controller.restore(&[handle]);
                                    self.status = if errors.is_empty() {
                                        format!("FENÊTRE RESTAURÉE  •  {}", window.title)
                                    } else {
                                        errors.join("  •  ")
                                    };
                                    self.drafts.remove(&handle);
                                    self.refresh();
                                }
                                ui.add_space(8.0);
                            }
                            if self.windows.is_empty() {
                                ui.label(
                                    RichText::new(
                                        "Aucune fenêtre détectée. Cliquez sur ACTUALISER pour réessayer.",
                                    )
                                    .color(muted),
                                );
                            } else if windows_are_filtered_out(&self.windows, &self.search) {
                                ui.label(RichText::new("Aucun résultat.").color(muted));
                            }
                        });

                    ui.separator();
                    ui.label(RichText::new(&self.status).color(muted));
                });
            ctx.request_repaint_after(std::time::Duration::from_millis(100));
        }
    }

    fn windows_are_filtered_out(windows: &[WindowInfo], query: &str) -> bool {
        let query = query.to_lowercase();
        !query.is_empty()
            && !windows.iter().any(|window| {
                window.title.to_lowercase().contains(&query)
                    || window.process.to_lowercase().contains(&query)
            })
    }

    fn enumerate_windows() -> Vec<WindowInfo> {
        let mut result: Vec<WindowInfo> = Vec::new();
        let own_process = unsafe { GetCurrentProcessId() };
        unsafe {
            EnumWindows(
                Some(enum_window_callback),
                &mut result as *mut Vec<WindowInfo> as isize,
            );
        }
        result.retain(|window| {
            let mut process_id = 0;
            unsafe { GetWindowThreadProcessId(hwnd(window.handle), &mut process_id) };
            process_id != own_process
        });
        result
    }

    unsafe extern "system" fn enum_window_callback(handle: Hwnd, data: isize) -> i32 {
        if IsWindowVisible(handle) == 0 {
            return 1;
        }
        let title_len = GetWindowTextLengthW(handle);
        if title_len <= 0 {
            return 1;
        }
        let mut title_buffer = vec![0_u16; title_len as usize + 1];
        let copied = GetWindowTextW(handle, title_buffer.as_mut_ptr(), title_buffer.len() as i32);
        if copied <= 0 {
            return 1;
        }
        title_buffer.truncate(copied as usize);
        let title = String::from_utf16_lossy(&title_buffer);
        let mut process_id = 0;
        GetWindowThreadProcessId(handle, &mut process_id);
        let process = process_name(process_id);
        let windows = &mut *(data as *mut Vec<WindowInfo>);
        windows.push(WindowInfo {
            handle: handle as isize,
            title,
            process,
        });
        1
    }

    fn process_name(process_id: u32) -> String {
        unsafe {
            let process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, process_id);
            if process.is_null() {
                return "Inconnu".into();
            }
            let mut buffer = vec![0_u16; 32_768];
            let mut size = buffer.len() as u32;
            let success =
                QueryFullProcessImageNameW(process, 0, buffer.as_mut_ptr(), &mut size) != 0;
            CloseHandle(process);
            if !success {
                return "Inconnu".into();
            }
            buffer.truncate(size as usize);
            OsString::from_wide(&buffer)
                .to_string_lossy()
                .rsplit(['\\', '/'])
                .next()
                .unwrap_or("Inconnu")
                .trim_end_matches(".exe")
                .to_owned()
        }
    }

    fn set_glass_effect(handle: Hwnd, enabled: bool) -> bool {
        let mut policy = AccentPolicy {
            state: if enabled {
                ACCENT_ENABLE_ACRYLIC_BLUR_BEHIND
            } else {
                ACCENT_DISABLED
            },
            flags: 0,
            gradient_color: if enabled { GLASS_TINT } else { 0 },
            animation_id: 0,
        };
        let mut data = WindowCompositionAttributeData {
            attribute: WCA_ACCENT_POLICY,
            data: &mut policy as *mut AccentPolicy as *mut c_void,
            size_of_data: mem::size_of::<AccentPolicy>(),
        };
        unsafe {
            let module_name: Vec<u16> = "user32.dll\0".encode_utf16().collect();
            let module = GetModuleHandleW(module_name.as_ptr());
            if module.is_null() {
                return false;
            }
            let Some(function) =
                GetProcAddress(module, c"SetWindowCompositionAttribute".as_ptr().cast())
            else {
                return false;
            };
            let function: SetWindowCompositionAttributeFn = mem::transmute(function);
            function(handle, &mut data) != 0
        }
    }

    fn hwnd(handle: isize) -> Hwnd {
        handle as Hwnd
    }

    unsafe fn set_window_long(handle: Hwnd, index: i32, value: isize) -> bool {
        SetLastError(0);
        let previous = SetWindowLongPtrW(handle, index, value);
        previous != 0 || GetLastError() == 0
    }

    unsafe fn last_error(context: &str) -> String {
        let code = GetLastError();
        if code == 0 {
            context.to_owned()
        } else {
            format!("{context} (erreur Windows {code})")
        }
    }

    unsafe fn window_title(handle: isize) -> String {
        let len = GetWindowTextLengthW(hwnd(handle));
        if len <= 0 {
            return format!("Fenêtre {handle}");
        }
        let mut buffer = vec![0_u16; len as usize + 1];
        let copied = GetWindowTextW(hwnd(handle), buffer.as_mut_ptr(), buffer.len() as i32);
        if copied <= 0 {
            return format!("Fenêtre {handle}");
        }
        buffer.truncate(copied as usize);
        String::from_utf16_lossy(&buffer)
    }

    pub fn run() -> eframe::Result {
        let options = eframe::NativeOptions {
            viewport: egui::ViewportBuilder::default()
                .with_inner_size(Vec2::new(1120.0, 760.0))
                .with_min_inner_size(Vec2::new(800.0, 560.0)),
            ..Default::default()
        };
        eframe::run_native(
            "NEXUS | Contrôle des fenêtres",
            options,
            Box::new(|cc| {
                cc.egui_ctx.set_visuals(egui::Visuals::dark());
                Ok(Box::new(NexusApp::new()))
            }),
        )
    }
}

#[cfg(windows)]
fn main() -> eframe::Result {
    app::run()
}

#[cfg(not(windows))]
fn main() {
    eprintln!("NEXUS est une application Windows.");
}
