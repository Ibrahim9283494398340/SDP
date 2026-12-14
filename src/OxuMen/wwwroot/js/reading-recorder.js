// Record Results page: records the child reading, sends it to the server
// (which asks Gemini for a transcript) and fills in the result fields.
(function () {
    'use strict';

    const panel = document.getElementById('reading-recorder');

    if (!panel) {
        return;
    }

    const startButton = document.getElementById('record-start');
    const stopButton = document.getElementById('record-stop');
    const timer = document.getElementById('record-timer');
    const fileInput = document.getElementById('record-file');
    const playback = document.getElementById('record-playback');
    const transcribeButton = document.getElementById('record-transcribe');
    const status = document.getElementById('record-status');
    const result = document.getElementById('record-result');
    const transcriptBox = document.getElementById('record-transcript');
    const wordsBlock = document.getElementById('record-words-block');
    const wordsBox = document.getElementById('record-words');
    const passageBox = document.getElementById('passage-text');

    let recorder = null;
    let chunks = [];
    let startedAt = 0;
    let timerId = null;

    // The recording to send and its length in seconds.
    let audioBlob = null;
    let audioName = 'reading.webm';
    let durationSeconds = null;

    function setStatus(text, kind) {
        status.textContent = text || '';
        status.className = 'small mt-2' +
            (kind === 'error' ? ' text-danger' : kind === 'ok' ? ' text-success' : ' text-muted');
    }

    function formatTime(seconds) {
        const whole = Math.floor(seconds);
        return Math.floor(whole / 60) + ':' + String(whole % 60).padStart(2, '0');
    }

    function pickMimeType() {
        const choices = [
            'audio/webm;codecs=opus',
            'audio/webm',
            'audio/ogg;codecs=opus',
            'audio/mp4'
        ];

        if (!window.MediaRecorder || !MediaRecorder.isTypeSupported) {
            return '';
        }

        return choices.find(type => MediaRecorder.isTypeSupported(type)) || '';
    }

    function useRecording(blob, name, seconds) {
        audioBlob = blob;
        audioName = name;
        durationSeconds = seconds;

        if (playback.src) {
            URL.revokeObjectURL(playback.src);
        }

        playback.src = URL.createObjectURL(blob);
        playback.classList.remove('d-none');
        transcribeButton.disabled = false;
    }

    async function startRecording() {
        if (!navigator.mediaDevices || !window.MediaRecorder) {
            setStatus('Bu brauzer səs yaza bilmir. Əvəzində səs faylı seçin.', 'error');
            return;
        }

        let stream;

        try {
            stream = await navigator.mediaDevices.getUserMedia({ audio: true });
        } catch (error) {
            setStatus(
                window.isSecureContext
                    ? 'Mikrofona icazə verilmədi. Brauzerdə icazə verib yenidən cəhd edin.'
                    : 'Mikrofon yalnız https:// ünvanında (və ya localhost-da) işləyir.',
                'error');
            return;
        }

        const mimeType = pickMimeType();
        recorder = mimeType ? new MediaRecorder(stream, { mimeType }) : new MediaRecorder(stream);
        chunks = [];

        recorder.addEventListener('dataavailable', event => {
            if (event.data && event.data.size > 0) {
                chunks.push(event.data);
            }
        });

        recorder.addEventListener('stop', () => {
            stream.getTracks().forEach(track => track.stop());
            clearInterval(timerId);

            const seconds = (performance.now() - startedAt) / 1000;
            const type = recorder.mimeType || mimeType || 'audio/webm';
            const extension = type.includes('mp4') ? 'm4a' : type.includes('ogg') ? 'ogg' : 'webm';

            useRecording(new Blob(chunks, { type }), 'reading.' + extension, seconds);
            setStatus(formatTime(seconds) + ' yazıldı. Dinləyin, sonra mətnə çevirin.');

            startButton.disabled = false;
            stopButton.disabled = true;
            fileInput.disabled = false;
        });

        recorder.start(1000);
        startedAt = performance.now();
        timer.textContent = '0:00';
        timerId = setInterval(() => {
            timer.textContent = formatTime((performance.now() - startedAt) / 1000);
        }, 250);

        startButton.disabled = true;
        stopButton.disabled = false;
        fileInput.disabled = true;
        transcribeButton.disabled = true;
        setStatus('Yazılır… uşaq bitirəndə Dayandır düyməsini basın.');
    }

    function stopRecording() {
        if (recorder && recorder.state !== 'inactive') {
            recorder.stop();
        }
    }

    // A recording made elsewhere, e.g. on a phone.
    function chooseFile() {
        const file = fileInput.files && fileInput.files[0];

        if (!file) {
            return;
        }

        useRecording(file, file.name, null);
        setStatus('Səs faylı seçildi. Mətnə çevirdikdən sonra müddət xanasını yoxlayın.');

        // Read the length from the file; some formats do not report it.
        playback.addEventListener('loadedmetadata', function onMetadata() {
            playback.removeEventListener('loadedmetadata', onMetadata);

            if (isFinite(playback.duration) && playback.duration > 0) {
                durationSeconds = playback.duration;
                timer.textContent = formatTime(playback.duration);
            }
        });
    }

    function setField(id, value) {
        const field = document.getElementById(id);

        if (field && value !== null && value !== undefined) {
            field.value = value;
            field.dispatchEvent(new Event('change', { bubbles: true }));
        }
    }

    function showWords(words) {
        wordsBox.textContent = '';

        if (!words || words.length === 0) {
            wordsBlock.classList.add('d-none');
            return;
        }

        words.forEach((word, index) => {
            const span = document.createElement('span');
            span.textContent = word.text;

            if (!word.correct) {
                span.className = 'text-danger text-decoration-underline fw-semibold';
            }

            wordsBox.appendChild(span);

            if (index < words.length - 1) {
                wordsBox.appendChild(document.createTextNode(' '));
            }
        });

        wordsBlock.classList.remove('d-none');
    }

    async function transcribe() {
        if (!audioBlob) {
            return;
        }

        const tokenField = document.querySelector('input[name="__RequestVerificationToken"]');
        const data = new FormData();
        data.append('audio', audioBlob, audioName);
        data.append('passage', passageBox.value || '');

        if (tokenField) {
            data.append('__RequestVerificationToken', tokenField.value);
        }

        transcribeButton.disabled = true;
        startButton.disabled = true;
        setStatus('Gemini ilə mətnə çevrilir… bir neçə saniyə çəkə bilər.');

        try {
            const response = await fetch(panel.dataset.transcribeUrl, {
                method: 'POST',
                body: data,
                credentials: 'same-origin'
            });

            let body = null;

            try {
                body = await response.json();
            } catch {
                body = null;
            }

            if (!response.ok) {
                const message = (body && body.message) ||
                    (response.status === 429
                        ? 'Bir dəqiqədə çox sayda sorğu göndərildi. Gözləyib yenidən cəhd edin.' : 'Mətnə çevirmək alınmadı (' + response.status + ').');

                setStatus(message, 'error');
                return;
            }

            transcriptBox.textContent = body.transcript || '(heç nə eşidilmədi)';
            result.classList.remove('d-none');
            showWords(body.words);

            setField('Input_TotalWordsRead', body.totalWordsRead);
            setField('Input_CorrectWordsRead', body.correctWordsRead);

            if (durationSeconds) {
                setField('Input_DurationSeconds', durationSeconds.toFixed(2));
            }

            setStatus(
                body.correctWordsRead === null
                    ? 'Oxunan sözlərin sayı dolduruldu. Düzgün sözləri saymaq üçün oxu mətnini yapışdırın və ya özünüz yazın.' : 'Xanalar dolduruldu. Yoxlayın, sonra nəticəni yadda saxlayın.',
                'ok');
        } catch (error) {
            setStatus('Serverlə əlaqə qurulmadı. Bağlantını yoxlayıb yenidən cəhd edin.', 'error');
        } finally {
            transcribeButton.disabled = false;
            startButton.disabled = false;
        }
    }

    startButton.addEventListener('click', startRecording);
    stopButton.addEventListener('click', stopRecording);
    fileInput.addEventListener('change', chooseFile);
    transcribeButton.addEventListener('click', transcribe);
})();
