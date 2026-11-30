package com.projectgraphite.duet.ui.design

import androidx.compose.ui.unit.dp
import org.junit.Assert.assertEquals
import org.junit.Test

class AdaptiveTest {
    @Test
    fun columnsFitTheWidthAndStayWithinTheLimits() {
        assertEquals(1, fitColumns(100.dp, 150.dp, 12.dp))
        assertEquals(2, fitColumns(312.dp, 150.dp, 12.dp))
        assertEquals(3, fitColumns(1000.dp, 280.dp, 12.dp, 3))
        assertEquals(8, fitColumns(1000.dp, 76.dp, 0.dp, 8))
    }

    @Test
    fun rowsAreBalancedInsteadOfLeavingOneAlone() {
        assertEquals(2, balancedRowSize(4, 3))
        assertEquals(2, balancedRowSize(2, 3))
        assertEquals(3, balancedRowSize(3, 3))
        assertEquals(1, balancedRowSize(5, 1))
        assertEquals(1, balancedRowSize(0, 3))
    }
}
