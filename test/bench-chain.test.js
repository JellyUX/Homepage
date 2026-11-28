import { describe, it, expect, vi, afterEach } from 'vitest';
import { timedChain } from '../bench/perf-bench-browser.mjs';

const user = '/Users/3d5344e888ab4e9bbc60972491e9f19f';
const chunk = '/56213\\.[0-9a-f]+\\.chunk\\.js';
const entries = (list, marks = []) => vi.spyOn(performance, 'getEntriesByType').mockImplementation((type) => (type === 'mark'
    ? marks.map(([name, startTime]) => ({ name, startTime }))
    : list.map(([name, startTime, responseEnd]) => ({ name: `http://localhost:8112${name}`, startTime, responseEnd }))));

describe('timed chain of a home load (PS 1.4 point 2)', () => {
    afterEach(() => { vi.restoreAllMocks(); });

    it('estimates the loadSections call by the first request it sends after its chunk', () => {
        entries([[user, 400, 433], ['/web/home.ab12.chunk.js', 450, 453], ['/web/56213.cd34.chunk.js', 457, 460], ['/UserViews?userId=x', 460, 487]]);
        const c = timedChain({ firstSection: 560, chunk });
        expect(c.loadSectionsCallEstMs).toBe(460);
        expect(c.loadSectionsCallFromChunk).toBe(0);
    });

    it('falls back to the chunk end when the rows reuse data fetched before the chunk (native, UserViews cached)', () => {
        entries([[user, 400, 433], ['/UserViews?userId=x', 440, 470], ['/web/home.ab12.chunk.js', 450, 453], ['/web/56213.cd34.chunk.js', 457, 893]]);
        const c = timedChain({ firstSection: 1267, chunk });
        expect(c.loadSectionsCallEstMs).toBe(893);
        expect(c.loadSectionsCallFromChunk).toBe(1);
    });

    it('reads the arrival of Sections against the loadSections call from the product marks (PERF-09.a)', () => {
        entries(
            [[user, 400, 433], ['/JuxHomepage/Sections?userId=x&page=0', 440, 470], ['/web/56213.cd34.chunk.js', 457, 600]],
            [['jux:sections-sent', 439.6], ['jux:sections-arrived', 471.2], ['jux:loadsections', 612.4], ['jux:loadsections', 9000]]);
        const c = timedChain({ firstSection: 700, chunk });
        expect(c.sectionsSentMarkMs).toBe(440);
        expect(c.sectionsArrivedMarkMs).toBe(471);
        expect(c.loadSectionsMarkMs).toBe(612);
        expect(c.sectionsAheadMs).toBe(141);
        expect(c.sectionsAheadFromMarks).toBe(1);
    });

    it('reports a Sections answer that arrives after the loadSections call as a negative lead', () => {
        entries([], [['jux:sections-sent', 100], ['jux:loadsections', 300], ['jux:sections-arrived', 520]]);
        const c = timedChain({ firstSection: 700, chunk });
        expect(c.sectionsAheadMs).toBe(-220);
    });

    it('estimates the lead from Resource Timing on a build that places no mark', () => {
        entries([[user, 400, 433], ['/web/56213.cd34.chunk.js', 457, 460], ['/JuxHomepage/Sections?userId=x&page=0', 462, 480]]);
        const c = timedChain({ firstSection: 560, chunk });
        expect(c.loadSectionsMarkMs).toBeNull();
        expect(c.sectionsAheadMs).toBe(-18);
        expect(c.sectionsAheadFromMarks).toBe(0);
    });

    it('gives no lead on a home that never asks for Sections (native)', () => {
        entries([[user, 400, 433], ['/web/56213.cd34.chunk.js', 457, 460], ['/UserViews?userId=x', 460, 487]]);
        expect(timedChain({ firstSection: 560, chunk }).sectionsAheadMs).toBeNull();
    });
});
