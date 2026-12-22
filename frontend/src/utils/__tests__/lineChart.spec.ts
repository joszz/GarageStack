import { describe, it, expect } from 'vitest'
import { singleLineChart } from '../lineChart'

const theme = { text: '#111', grid: '#222' }

describe('singleLineChart', () => {
  it('draws one smooth series without dots, a legend or an animation', () => {
    const chart = singleLineChart(theme, ['08:00', '08:05'], {
      label: 'Speed (km/h)',
      data: [10, 20],
      borderColor: '#00f',
    })

    expect(chart.data.labels).toEqual(['08:00', '08:05'])
    expect(chart.data.datasets).toEqual([
      {
        label: 'Speed (km/h)',
        data: [10, 20],
        borderColor: '#00f',
        tension: 0.3,
        pointRadius: 0,
        pointHoverRadius: 4,
      },
    ])
    expect(chart.options.animation).toBe(false)
    expect(chart.options.maintainAspectRatio).toBe(false)
    expect(chart.options.plugins?.legend?.display).toBe(false)
    expect(chart.options.interaction).toEqual({ mode: 'index', intersect: false })
  })

  it('lets the series ask for dots', () => {
    const chart = singleLineChart(theme, ['a'], { data: [1], pointRadius: 3, pointHoverRadius: 5 })

    expect(chart.data.datasets[0]).toMatchObject({ pointRadius: 3, pointHoverRadius: 5 })
  })

  it('colours both axes from the theme and keeps the labels along the bottom to five', () => {
    const { scales } = singleLineChart(theme, [], { data: [] }).options

    expect(scales?.x).toEqual({
      grid: { color: '#222' },
      border: { color: '#222' },
      ticks: { color: '#111', maxRotation: 0, autoSkip: true, maxTicksLimit: 5 },
    })
    expect(scales?.y).toEqual({
      grid: { color: '#222' },
      border: { color: '#222' },
      ticks: { color: '#111' },
    })
  })

  it('sets only what the value axis asks for', () => {
    const { scales } = singleLineChart(
      theme,
      [],
      { data: [] },
      { min: 0, beginAtZero: true, precision: 0, title: 'kW' },
    ).options

    expect(scales?.y).toEqual({
      grid: { color: '#222' },
      border: { color: '#222' },
      min: 0,
      beginAtZero: true,
      ticks: { color: '#111', precision: 0 },
      title: { display: true, text: 'kW', color: '#111' },
    })
  })
})
